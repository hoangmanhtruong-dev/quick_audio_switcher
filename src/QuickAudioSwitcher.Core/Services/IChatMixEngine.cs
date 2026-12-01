using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    /// <summary>
    /// Service for controlling Virtual Chat-Mix balance between voice chat applications and game/media audio.
    /// </summary>
    public interface IChatMixEngine : IDisposable
    {
        /// <summary>
        /// Fired whenever the Chat-Mix balance or volume scales change.
        /// </summary>
        event EventHandler<ChatMixState>? BalanceChanged;

        /// <summary>
        /// Current balance value between -1.0f (pure Game) and +1.0f (pure Chat).
        /// </summary>
        float Balance { get; }

        /// <summary>
        /// Current state snapshot of the Chat-Mix engine.
        /// </summary>
        ChatMixState CurrentState { get; }

        /// <summary>
        /// Indicates whether Chat-Mix is active (non-zero balance).
        /// </summary>
        bool IsActive { get; }

        /// <summary>
        /// Sets the balance to a specific value in [-1.0f, +1.0f].
        /// </summary>
        void SetBalance(float balance);

        /// <summary>
        /// Adjusts the balance by a relative delta (e.g. +0.05f or -0.05f).
        /// </summary>
        void Nudge(float delta);

        /// <summary>
        /// Resets the balance back to 0.0f (50:50 center, 100% Game / 100% Chat).
        /// </summary>
        void Reset();

        /// <summary>
        /// Registers a process name to be classified as a voice chat application.
        /// </summary>
        void RegisterCustomChatApp(string processName);

        /// <summary>
        /// Registers a process name to be explicitly classified as a game/media application.
        /// </summary>
        void RegisterCustomGameApp(string processName);

        /// <summary>
        /// Re-applies the current Chat-Mix volume scaling to all active audio sessions.
        /// </summary>
        void ApplyCurrentMix();
    }
}
