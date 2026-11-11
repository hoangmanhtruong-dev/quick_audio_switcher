using System;

namespace QuickAudioSwitcher.Core.Services
{
    public enum IslandState { Rest, Peek, Notice, Panel }

    /// <summary>One line the island announces (a device changed, a volume key was pressed...).</summary>
    public sealed record IslandNotice(string Kind, string Title, string Text, string? Icon = null,
        string? ActionLabel = null, string? ActionId = null, string? ActionDeviceId = null, TimeSpan? Duration = null)
    {
        public bool IsInteractive => !string.IsNullOrEmpty(ActionLabel);
    }

    /// <summary>
    /// The island's brain, kept apart from the drawing so it can be tested without a window. Three shapes:
    ///  - Rest:   the small resting pill.
    ///  - Peek:   the pointer has rested on the pill for 150 ms; it grows into quick controls and shrinks 400 ms after the pointer leaves.
    ///  - Notice: one announcement, then back to rest after 2.5 s (5 s when it carries a button).
    ///  - Panel:  a click opens the full device list; it stays until closed (choice, Esc, click elsewhere). Hovering does not change it.
    ///
    /// Rules: a notice never interrupts a Peek (the content is updated in place instead); only the newest notice is
    /// kept (old audio news is worthless); the pointer entering during a notice turns it into a Peek and cancels its timer.
    /// Time is passed in, and <see cref="NextDeadline"/> tells the caller when to call <see cref="Tick"/> again, so nothing polls while idle.
    /// </summary>
    public sealed class IslandStateMachine
    {
        public static readonly TimeSpan HoverDelay = TimeSpan.FromMilliseconds(150);
        public static readonly TimeSpan LeaveDelay = TimeSpan.FromMilliseconds(400);
        public static readonly TimeSpan DefaultNoticeTime = TimeSpan.FromMilliseconds(2500);
        public static readonly TimeSpan InteractiveNoticeTime = TimeSpan.FromSeconds(5);

        private DateTime? _hoverAt, _leaveAt, _noticeEndsAt;
        private bool _pointerInside, _canPeek;

        public IslandState State { get; private set; } = IslandState.Rest;
        public IslandNotice? Notice { get; private set; }

        /// <summary>The state changed (also raised when a new notice replaces the one on screen).</summary>
        public event Action<IslandState>? StateChanged;
        /// <summary>A notice arrived while a Peek was open: refresh the Peek's content, do not change shape.</summary>
        public event Action<IslandNotice>? NoticeAbsorbed;

        /// <summary>When <see cref="Tick"/> next has something to do, or null when nothing is pending.</summary>
        public DateTime? NextDeadline
        {
            get
            {
                DateTime? best = null;
                foreach (var d in new[] { _hoverAt, _leaveAt, _noticeEndsAt })
                    if (d.HasValue && (!best.HasValue || d < best)) best = d;
                return best;
            }
        }

        /// <param name="canPeek">False when the resting base is something else (the music pill opens its own card).</param>
        public void PointerEntered(DateTime now, bool canPeek = true)
        {
            _pointerInside = true;
            _canPeek = canPeek;
            _leaveAt = null;
            if (!canPeek || State == IslandState.Panel) return;

            if (State == IslandState.Notice) { _noticeEndsAt = null; Notice = null; Set(IslandState.Peek); }
            else if (State == IslandState.Rest) _hoverAt = now + HoverDelay;
        }

        public void PointerLeft(DateTime now)
        {
            _pointerInside = false;
            _hoverAt = null;
            if (State == IslandState.Peek) _leaveAt = now + LeaveDelay;
        }

        public void Notify(IslandNotice notice, DateTime now)
        {
            if (State is IslandState.Peek or IslandState.Panel)
            {
                NoticeAbsorbed?.Invoke(notice);
                return;
            }

            Notice = notice;
            _hoverAt = null;
            _noticeEndsAt = now + (notice.Duration ?? (notice.IsInteractive ? InteractiveNoticeTime : DefaultNoticeTime));
            if (State == IslandState.Notice) StateChanged?.Invoke(State);   // replaced in place
            else Set(IslandState.Notice);
        }

        public void Tick(DateTime now)
        {
            if (_hoverAt.HasValue && now >= _hoverAt.Value)
            {
                _hoverAt = null;
                if (State == IslandState.Rest && _pointerInside && _canPeek) Set(IslandState.Peek);
            }
            if (_leaveAt.HasValue && now >= _leaveAt.Value)
            {
                _leaveAt = null;
                if (State == IslandState.Peek && !_pointerInside) Set(IslandState.Rest);
            }
            if (_noticeEndsAt.HasValue && now >= _noticeEndsAt.Value)
            {
                _noticeEndsAt = null;
                if (State == IslandState.Notice)
                {
                    Notice = null;
                    Set(IslandState.Rest);
                }
            }
        }

        /// <summary>The island was clicked: open the full panel (from any shape).</summary>
        public void Click(DateTime now)
        {
            if (State == IslandState.Panel) return;
            _hoverAt = _leaveAt = _noticeEndsAt = null;
            Notice = null;
            Set(IslandState.Panel);
        }

        /// <summary>The panel was dismissed (choice made, Esc, click elsewhere).</summary>
        public void ClosePanel()
        {
            if (State == IslandState.Panel) Set(IslandState.Rest);
        }

        /// <summary>Back to rest at once (island switched off, user dismissed).</summary>
        public void Reset()
        {
            _hoverAt = _leaveAt = _noticeEndsAt = null;
            Notice = null;
            if (State != IslandState.Rest) Set(IslandState.Rest);
        }

        private void Set(IslandState state)
        {
            State = state;
            StateChanged?.Invoke(state);
        }
    }
}
