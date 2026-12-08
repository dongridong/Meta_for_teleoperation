using System;

namespace HandTrackingViz
{
    /// <summary>
    /// What the operator has asked the robot side to do. Switched by voice
    /// ("hey why" + command, see VoiceCommandListener), shown under the status
    /// dots and published in every frame as <c>"mode"</c> (SCHEMA.md).
    /// </summary>
    public enum OperatorMode
    {
        Normal = 0,   // 평시 상태
        Box = 1,      // box handling
    }

    /// <summary>
    /// Process-wide current mode. Main thread only.
    ///
    /// <see cref="Seq"/> counts accepted commands, including one that names the
    /// mode already in effect, so a receiver can tell "said BOX again" from
    /// "nothing happened" without watching for a state change.
    /// </summary>
    public static class OperatorState
    {
        public static OperatorMode Mode { get; private set; } = OperatorMode.Normal;
        public static int Seq { get; private set; }

        /// <summary>Raised after every accepted command (also a repeat of the same mode).</summary>
        public static event Action Changed;

        public static void Set(OperatorMode mode)
        {
            Mode = mode;
            Seq++;
            Changed?.Invoke();
        }

        /// <summary>Wire value of <c>mode.state</c>.</summary>
        public static string WireName(OperatorMode mode)
        {
            return mode == OperatorMode.Box ? "box" : "normal";
        }

        /// <summary>Text under the status dots.</summary>
        public static string DisplayName(OperatorMode mode)
        {
            return mode == OperatorMode.Box ? "BOX handling" : "Normal";
        }
    }
}
