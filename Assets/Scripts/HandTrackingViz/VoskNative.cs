using System;
using System.Runtime.InteropServices;
using System.Text;

namespace HandTrackingViz
{
    /// <summary>
    /// Minimal P/Invoke binding to the Vosk C API (libvosk.so). Only the calls
    /// VoiceCommandListener needs, so no third-party C# wrapper is pulled in.
    ///
    /// The native library is NOT in the repo: copy the arm64-v8a libvosk.so from
    /// the vosk-android AAR to Assets/Plugins/Android/libs/arm64-v8a/ — see the
    /// "Voice commands" section of SETUP.md.
    ///
    /// Strings are passed as NUL-terminated UTF-8 byte arrays and read back by
    /// hand, rather than relying on string marshalling attributes, so the
    /// behaviour is the same under Mono and IL2CPP.
    /// </summary>
    internal static class VoskNative
    {
        private const string Lib = "vosk";

        [DllImport(Lib)] public static extern void vosk_set_log_level(int level);

        [DllImport(Lib)] public static extern IntPtr vosk_model_new(byte[] path);
        [DllImport(Lib)] public static extern void vosk_model_free(IntPtr model);

        [DllImport(Lib)] public static extern IntPtr vosk_recognizer_new_grm(IntPtr model, float sampleRate, byte[] grammar);
        [DllImport(Lib)] public static extern void vosk_recognizer_free(IntPtr recognizer);

        /// <summary>
        /// Feeds <paramref name="length"/> 16-bit samples. Returns 1 when an
        /// utterance has ended (read it with vosk_recognizer_result), 0 while it
        /// continues, -1 on error.
        /// </summary>
        [DllImport(Lib)] public static extern int vosk_recognizer_accept_waveform_s(IntPtr recognizer, short[] data, int length);

        [DllImport(Lib)] public static extern IntPtr vosk_recognizer_result(IntPtr recognizer);

        public static byte[] Utf8(string s)
        {
            byte[] raw = Encoding.UTF8.GetBytes(s);
            var z = new byte[raw.Length + 1];   // trailing NUL
            Buffer.BlockCopy(raw, 0, z, 0, raw.Length);
            return z;
        }

        /// <summary>Reads a NUL-terminated UTF-8 string owned by Vosk.</summary>
        public static string FromUtf8(IntPtr p)
        {
            if (p == IntPtr.Zero) return null;
            int len = 0;
            while (Marshal.ReadByte(p, len) != 0) len++;
            var bytes = new byte[len];
            Marshal.Copy(p, bytes, 0, len);
            return Encoding.UTF8.GetString(bytes);
        }
    }
}
