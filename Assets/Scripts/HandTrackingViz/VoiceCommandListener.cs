using System;
using System.Collections;
using System.Collections.Concurrent;
using System.IO;
using System.IO.Compression;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Networking;
#if UNITY_ANDROID
using UnityEngine.Android;
#endif

namespace HandTrackingViz
{
    // ====================================================================
    // VoiceCommandListener
    // --------------------------------------------------------------------
    // Offline voice commands (Vosk) that switch OperatorState.Mode.
    //
    //   "hey why"            -> wake: listens for a command for a few seconds
    //   "normal"             -> OperatorMode.Normal   (only while awake)
    //   "box"                -> OperatorMode.Box      (only while awake)
    //   "hey why box"        -> wake + command in one breath also works
    //
    // Recognition is restricted to a grammar of exactly these phrases (plus
    // "[unk]" for everything else), which makes a small model accurate and
    // keeps ordinary speech from triggering anything: without the wake phrase
    // a command word is ignored.
    //
    // Pipeline:
    //   main thread   Microphone (looping clip) -> fixed 50 ms float blocks
    //   worker thread resample to 16 kHz -> int16 -> Vosk recognizer
    //   main thread   finished utterances -> wake / command logic -> mode
    //
    // The model ships zipped in StreamingAssets/Vosk/ and is unpacked to
    // persistentDataPath on first launch (Vosk needs real files; StreamingAssets
    // on Android live inside the APK). libvosk.so and the model zip are not in
    // the repo — see "Voice commands" in SETUP.md.
    //
    // Created at runtime by PoseFramePublisher (enableVoiceCommands). Add the
    // component to the publisher's GameObject by hand to change the phrases or
    // the model in the Inspector; the publisher reuses an existing one.
    // ====================================================================
    public sealed class VoiceCommandListener : MonoBehaviour
    {
        private const int VoskRate = 16000;
        private const float BlockSeconds = 0.05f;
        private const int MaxQueuedBlocks = 100;       // 5 s of audio; older blocks are dropped

        [Header("Model")]
        [Tooltip("Vosk model zip under Assets/StreamingAssets/Vosk/. The default English small " +
                 "model recognises \"hey why\" (헤이 와이) well. For a Korean model, also change the phrases.")]
        public string modelZip = "vosk-model-small-en-us-0.15.zip";

        [Header("Phrases (lower case, words must exist in the model's vocabulary)")]
        public string wakePhrase = "hey why";
        public string[] normalPhrases = { "normal" };
        public string[] boxPhrases = { "box" };

        [Tooltip("Seconds after the wake phrase during which a command is accepted.")]
        public float commandWindowSeconds = 5f;

        [Header("Debug")]
        public bool logRecognized = true;

        // ---- status shown under the status dots (main thread only) ---------

        /// <summary>One short line about the voice pipeline, or null when it is
        /// simply waiting for the wake phrase (nothing worth showing).</summary>
        public static string StatusLine { get; private set; }

        /// <summary>True between the wake phrase and the command (or timeout).</summary>
        public static bool IsArmed { get; private set; }

        public static event Action StatusChanged;

        // ---- worker hand-off -----------------------------------------------

        private sealed class Block
        {
            public float[] samples;
        }

        private enum EventKind { Ready, Error, Result }

        private struct WorkerEvent
        {
            public EventKind kind;
            public string text;
        }

        private readonly ConcurrentQueue<Block> audioQueue = new ConcurrentQueue<Block>();
        private readonly ConcurrentQueue<Block> freeBlocks = new ConcurrentQueue<Block>();
        private readonly ConcurrentQueue<WorkerEvent> events = new ConcurrentQueue<WorkerEvent>();
        private readonly AutoResetEvent audioReady = new AutoResetEvent(false);
        private Thread worker;
        private volatile bool running;

        // ---- microphone (main thread) --------------------------------------

        private AudioClip clip;
        private int micRate;
        private int micChannels;
        private int blockFrames;
        private int readPos;
        private bool workerReady;
        private bool failed;
        private float armedUntil;

        // Android permission callbacks may arrive off the main thread: they only
        // set these, Update() acts on them.
        private volatile int permissionState;          // 0 pending, 1 granted, 2 denied
        private float permissionAskedAt;
        private float permissionRetryAt = -1f;
        private int permissionTries;

        [Serializable]
        private struct VoskResult
        {
            public string text;
        }

        // ------------------------------------------------------------ startup

        private void Start()
        {
#if UNITY_EDITOR
            SetStatus("voice: headset only");
            enabled = false;
#else
            SetStatus("voice: loading");
            RequestMicrophone();
            StartCoroutine(InstallModelAndStart());
#endif
        }

        private void RequestMicrophone()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                permissionState = 1;
                return;
            }

            // Another runtime permission (body tracking) is requested around the
            // same time. Android cancels an overlapping request, which arrives as
            // an instant "denied" — retried below, unlike a real denial.
            permissionState = 0;
            permissionTries++;
            permissionAskedAt = Time.unscaledTime;
            var callbacks = new PermissionCallbacks();
            callbacks.PermissionGranted += _ => permissionState = 1;
            callbacks.PermissionDenied += _ => permissionState = 2;
            Permission.RequestUserPermission(Permission.Microphone, callbacks);
#else
            permissionState = 1;
#endif
        }

        private IEnumerator InstallModelAndStart()
        {
            string modelName = Path.GetFileNameWithoutExtension(modelZip);
            string root = Path.Combine(Application.persistentDataPath, "vosk", modelName);
            string marker = Path.Combine(root, ".installed");

            if (!File.Exists(marker))
            {
                SetStatus("voice: unpacking model");
                string src = Path.Combine(Application.streamingAssetsPath, "Vosk", modelZip);
                if (!src.Contains("://")) src = new Uri(src).AbsoluteUri;
                string tmpZip = root + ".zip";
                Directory.CreateDirectory(Path.GetDirectoryName(tmpZip));

                using (var req = UnityWebRequest.Get(src))
                {
                    req.downloadHandler = new DownloadHandlerFile(tmpZip) { removeFileOnAbort = true };
                    yield return req.SendWebRequest();
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Fail($"model missing: StreamingAssets/Vosk/{modelZip}", req.error);
                        yield break;
                    }
                }

                // Unzipping ~40 MB takes a few seconds: off the main thread.
                Exception unzipError = null;
                bool unzipped = false;
                var unzip = new Thread(() =>
                {
                    try { Unzip(tmpZip, root); File.WriteAllText(marker, modelZip); }
                    catch (Exception e) { unzipError = e; }
                    finally
                    {
                        try { File.Delete(tmpZip); } catch { /* ignore */ }
                        unzipped = true;
                    }
                }) { IsBackground = true, Name = "Vosk.Unzip" };
                unzip.Start();
                while (!unzipped) yield return null;
                if (unzipError != null)
                {
                    Fail("model unpack failed", unzipError.ToString());
                    yield break;
                }
            }

            string modelPath = FindModelRoot(root);
            string grammar = BuildGrammar();
            running = true;
            worker = new Thread(() => WorkerLoop(modelPath, grammar)) { IsBackground = true, Name = "Vosk.Recognizer" };
            worker.Start();
        }

        private static void Unzip(string zipPath, string root)
        {
            if (Directory.Exists(root)) Directory.Delete(root, true);
            Directory.CreateDirectory(root);
            string rootFull = Path.GetFullPath(root) + Path.DirectorySeparatorChar;

            using (var zip = new ZipArchive(File.OpenRead(zipPath), ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string dest = Path.GetFullPath(Path.Combine(root, entry.FullName));
                    if (!dest.StartsWith(rootFull, StringComparison.Ordinal))
                        continue;   // refuse entries that would land outside root
                    if (entry.Name.Length == 0)
                    {
                        Directory.CreateDirectory(dest);
                        continue;
                    }
                    Directory.CreateDirectory(Path.GetDirectoryName(dest));
                    using (Stream input = entry.Open())
                    using (FileStream output = File.Create(dest))
                        input.CopyTo(output);
                }
            }
        }

        // Official model zips hold one top-level folder; accept a flat zip too.
        private static string FindModelRoot(string root)
        {
            if (Directory.Exists(Path.Combine(root, "conf"))) return root;
            foreach (string dir in Directory.GetDirectories(root))
                if (Directory.Exists(Path.Combine(dir, "conf"))) return dir;
            return root;
        }

        private string BuildGrammar()
        {
            var sb = new StringBuilder("[");
            void Add(string phrase)
            {
                if (sb.Length > 1) sb.Append(',');
                sb.Append('"').Append(phrase.Replace("\\", "\\\\").Replace("\"", "\\\"")).Append('"');
            }

            string wake = Normalize(wakePhrase);
            Add(wake);
            foreach (string p in normalPhrases) { Add(Normalize(p)); Add(wake + " " + Normalize(p)); }
            foreach (string p in boxPhrases) { Add(Normalize(p)); Add(wake + " " + Normalize(p)); }
            Add("[unk]");
            return sb.Append(']').ToString();
        }

        // ------------------------------------------------------------ runtime

        private void Update()
        {
            while (events.TryDequeue(out WorkerEvent e))
            {
                switch (e.kind)
                {
                    case EventKind.Ready:
                        workerReady = true;
                        break;
                    case EventKind.Error:
                        Fail(e.text, null);
                        return;
                    case EventKind.Result:
                        OnResult(e.text);
                        break;
                }
            }

            if (failed) return;

            if (permissionState == 2)
            {
                bool cancelled = Time.unscaledTime - permissionAskedAt < 1.5f;
                if (cancelled && permissionTries < 5)
                {
                    permissionState = 0;
                    permissionRetryAt = Time.unscaledTime + 2f;
                }
                else
                {
                    Fail("voice off: mic permission denied", null);
                    return;
                }
            }
            if (permissionRetryAt >= 0f && Time.unscaledTime >= permissionRetryAt)
            {
                permissionRetryAt = -1f;
                RequestMicrophone();
            }

            if (clip == null && workerReady && permissionState == 1)
                StartMicrophone();

            if (clip != null)
                PumpMicrophone();

            if (IsArmed && Time.unscaledTime >= armedUntil)
                SetArmed(false);
        }

        private void StartMicrophone()
        {
            if (Microphone.devices.Length == 0)
            {
                Fail("voice off: no microphone", null);
                return;
            }

            Microphone.GetDeviceCaps(null, out int minRate, out int maxRate);
            int rate = (minRate == 0 && maxRate == 0) ? VoskRate : Mathf.Clamp(VoskRate, minRate, maxRate);
            clip = Microphone.Start(null, true, 2, rate);
            if (clip == null)
            {
                Fail("voice off: microphone failed", null);
                return;
            }

            micRate = clip.frequency;
            micChannels = Mathf.Max(1, clip.channels);
            blockFrames = Mathf.Max(1, Mathf.RoundToInt(micRate * BlockSeconds));
            readPos = 0;
            Debug.Log($"[VoiceCommandListener] listening at {micRate} Hz, {micChannels} ch. " +
                      $"Say \"{wakePhrase}\" then a command.");
            SetStatus(null);
        }

        // Moves every complete 50 ms block the microphone has written since the
        // last frame to the worker. Fixed-size blocks let the arrays be pooled.
        private void PumpMicrophone()
        {
            int pos = Microphone.GetPosition(null);
            if (pos < 0) return;
            int total = clip.samples;
            int available = pos - readPos;
            if (available < 0) available += total;

            while (available >= blockFrames)
            {
                if (!freeBlocks.TryDequeue(out Block block))
                    block = new Block { samples = new float[blockFrames * micChannels] };
                clip.GetData(block.samples, readPos);   // wraps around the looping clip
                readPos = (readPos + blockFrames) % total;
                available -= blockFrames;

                if (audioQueue.Count >= MaxQueuedBlocks && audioQueue.TryDequeue(out Block stale))
                    freeBlocks.Enqueue(stale);
                audioQueue.Enqueue(block);
            }
            audioReady.Set();
        }

        private void OnResult(string json)
        {
            string text;
            try { text = JsonUtility.FromJson<VoskResult>(json).text; }
            catch { return; }

            text = Normalize((text ?? "").Replace("[unk]", " "));
            if (text.Length == 0) return;
            if (logRecognized) Debug.Log($"[VoiceCommandListener] heard \"{text}\"");

            string wake = Normalize(wakePhrase);
            string command = null;
            if (text == wake)
            {
                SetArmed(true);
                return;
            }
            if (text.StartsWith(wake + " ", StringComparison.Ordinal))
                command = text.Substring(wake.Length + 1);
            else if (IsArmed)
                command = text;

            if (command == null) return;   // a command word without the wake phrase

            if (Matches(command, normalPhrases)) Apply(OperatorMode.Normal);
            else if (Matches(command, boxPhrases)) Apply(OperatorMode.Box);
            else SetArmed(true);           // woke up but no known command: keep listening
        }

        private void Apply(OperatorMode mode)
        {
            SetArmed(false);
            OperatorState.Set(mode);
            Debug.Log($"[VoiceCommandListener] mode -> {OperatorState.WireName(mode)} (seq {OperatorState.Seq})");
        }

        private static bool Matches(string command, string[] phrases)
        {
            foreach (string p in phrases)
                if (command == Normalize(p)) return true;
            return false;
        }

        private static string Normalize(string s)
        {
            var parts = s.ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
            return string.Join(" ", parts);
        }

        private void SetArmed(bool armed)
        {
            if (armed) armedUntil = Time.unscaledTime + commandWindowSeconds;
            if (IsArmed == armed) return;
            IsArmed = armed;
            SetStatus(armed ? "listening..." : null);
        }

        private void SetStatus(string line)
        {
            StatusLine = line;
            StatusChanged?.Invoke();
        }

        private void Fail(string line, string detail)
        {
            failed = true;
            Debug.LogError($"[VoiceCommandListener] {line}" + (detail != null ? $" — {detail}" : ""));
            SetStatus(line.StartsWith("voice", StringComparison.Ordinal) ? line : "voice off: " + line);
            StopMicrophone();
            StopWorker();
        }

        // ------------------------------------------------------------- worker

        private void WorkerLoop(string modelPath, string grammar)
        {
            IntPtr model = IntPtr.Zero, recognizer = IntPtr.Zero;
            try
            {
                VoskNative.vosk_set_log_level(-1);
                model = VoskNative.vosk_model_new(VoskNative.Utf8(modelPath));
                if (model == IntPtr.Zero)
                {
                    Post(EventKind.Error, $"model load failed: {modelPath}");
                    return;
                }
                recognizer = VoskNative.vosk_recognizer_new_grm(model, VoskRate, VoskNative.Utf8(grammar));
                if (recognizer == IntPtr.Zero)
                {
                    Post(EventKind.Error, "recognizer creation failed (check phrases)");
                    return;
                }
                Post(EventKind.Ready, null);

                var resampler = new Resampler();
                short[] pcm = new short[0];

                while (running)
                {
                    audioReady.WaitOne(200);
                    while (running && audioQueue.TryDequeue(out Block block))
                    {
                        int n = resampler.Process(block.samples, micChannels, micRate, ref pcm);
                        freeBlocks.Enqueue(block);
                        if (n == 0) continue;

                        if (VoskNative.vosk_recognizer_accept_waveform_s(recognizer, pcm, n) == 1)
                            Post(EventKind.Result, VoskNative.FromUtf8(VoskNative.vosk_recognizer_result(recognizer)));
                    }
                }
            }
            catch (DllNotFoundException)
            {
                Post(EventKind.Error, "libvosk.so missing");
            }
            catch (Exception e)
            {
                Post(EventKind.Error, "recognizer crashed: " + e.Message);
            }
            finally
            {
                if (recognizer != IntPtr.Zero) VoskNative.vosk_recognizer_free(recognizer);
                if (model != IntPtr.Zero) VoskNative.vosk_model_free(model);
            }
        }

        private void Post(EventKind kind, string text)
        {
            events.Enqueue(new WorkerEvent { kind = kind, text = text });
        }

        /// <summary>
        /// Streaming down-sampler to 16 kHz int16: averages the input samples
        /// that fall into each output sample (a box filter, enough anti-aliasing
        /// for speech). Takes channel 0 only. Worker thread only.
        /// </summary>
        private sealed class Resampler
        {
            private float acc;
            private int count;
            private float phase;

            public int Process(float[] input, int channels, int inRate, ref short[] output)
            {
                float step = inRate / (float)VoskRate;   // input samples per output sample
                int frames = input.Length / channels;
                int max = Mathf.CeilToInt(frames / step) + 2;
                if (output.Length < max) output = new short[max];

                int n = 0;
                for (int i = 0; i < frames; i++)
                {
                    acc += input[i * channels];
                    count++;
                    phase += 1f;
                    if (phase >= step)
                    {
                        phase -= step;
                        float v = Mathf.Clamp(acc / count, -1f, 1f);
                        output[n++] = (short)(v * 32767f);
                        acc = 0f;
                        count = 0;
                    }
                }
                return n;
            }
        }

        // ----------------------------------------------------------- teardown

        private void OnApplicationPause(bool paused)
        {
            // The headset was taken off / app backgrounded: release the mic and
            // pick it up again on return (StartMicrophone runs from Update).
            if (paused) StopMicrophone();
        }

        private void StopMicrophone()
        {
            if (clip == null) return;
            Microphone.End(null);
            clip = null;
        }

        private void StopWorker()
        {
            running = false;
            audioReady.Set();
            try { worker?.Join(500); } catch { /* ignore */ }
            worker = null;
        }

        private void OnDestroy()
        {
            StopMicrophone();
            StopWorker();
            IsArmed = false;
            StatusLine = null;
        }
    }
}
