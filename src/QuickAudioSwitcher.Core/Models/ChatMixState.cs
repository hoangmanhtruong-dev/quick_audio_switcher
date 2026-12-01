using System;

namespace QuickAudioSwitcher.Core.Models
{
    /// <summary>
    /// Represents the current state of the Chat-Mix engine, including balance and volume scales.
    /// Balance ranges from -1.0f (100% Game / 0% Chat) to +1.0f (0% Game / 100% Chat).
    /// Balance 0.0f represents a 50:50 center (100% Game / 100% Chat).
    /// </summary>
    public class ChatMixState
    {
        /// <summary>
        /// Balance position between -1.0f (pure Game) and +1.0f (pure Chat). Default is 0.0f (center).
        /// </summary>
        public float Balance { get; set; } = 0.0f;

        /// <summary>
        /// Volume scale multiplier for game and media audio (0.0f to 1.0f).
        /// </summary>
        public float GameVolumeScale { get; set; } = 1.0f;

        /// <summary>
        /// Volume scale multiplier for voice chat applications (0.0f to 1.0f).
        /// </summary>
        public float ChatVolumeScale { get; set; } = 1.0f;

        /// <summary>
        /// Indicates whether Chat-Mix is active (i.e. balance != 0.0f).
        /// </summary>
        public bool IsActive { get; set; } = false;

        public ChatMixState()
        {
        }

        public ChatMixState(float balance, float gameVolumeScale, float chatVolumeScale, bool isActive)
        {
            Balance = balance;
            GameVolumeScale = gameVolumeScale;
            ChatVolumeScale = chatVolumeScale;
            IsActive = isActive;
        }

        public override string ToString() =>
            $"ChatMixState(Balance={Balance:F2}, GameScale={GameVolumeScale:F3}, ChatScale={ChatVolumeScale:F3}, IsActive={IsActive})";
    }
}
