using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Text;

namespace QuickAudioSwitcher.ViewModels
{
    /// <param name="Keywords">Extra search terms that are not displayed (e.g. "speakers headphones loa tai nghe").</param>
    public sealed record CommandPaletteItem(string Title, string Subtitle, Wpf.Ui.Controls.SymbolRegular Icon, Action Execute, string? Keywords = null)
    {
        internal string SearchText { get; } = CommandPaletteViewModel.Normalize(Title + " " + Subtitle + " " + Keywords);
    }

    /// <summary>
    /// Keyboard-first command palette ("type to switch"): every query word must appear in the title or subtitle,
    /// case- and diacritic-insensitive (so "loa" matches "Lòa", "tai nghe" matches "Tai Nghe"). Titles that start
    /// with the query rank first.
    /// </summary>
    public sealed class CommandPaletteViewModel : ViewModelBase
    {
        private readonly IReadOnlyList<CommandPaletteItem> _all;
        private string _query = "";
        private CommandPaletteItem? _selected;

        public CommandPaletteViewModel(IEnumerable<CommandPaletteItem> items)
        {
            _all = items?.ToList() ?? [];
            ApplyFilter();
        }

        public ObservableCollection<CommandPaletteItem> Results { get; } = [];

        public bool HasNoResults => Results.Count == 0;

        public string Query
        {
            get => _query;
            set
            {
                if (SetProperty(ref _query, value ?? ""))
                {
                    ApplyFilter();
                }
            }
        }

        public CommandPaletteItem? SelectedItem
        {
            get => _selected;
            set => SetProperty(ref _selected, value);
        }

        public void MoveSelection(int delta)
        {
            if (Results.Count == 0) return;
            int index = SelectedItem == null ? -1 : Results.IndexOf(SelectedItem);
            index = Math.Clamp(index + delta, 0, Results.Count - 1);
            SelectedItem = Results[index];
        }

        /// <summary>Runs the selected command. Returns false when nothing is selected.</summary>
        public bool ExecuteSelected()
        {
            var item = SelectedItem ?? Results.FirstOrDefault();
            if (item == null) return false;
            item.Execute();
            return true;
        }

        private void ApplyFilter()
        {
            var words = Normalize(_query).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string normalizedQuery = string.Join(' ', words);

            var matches = _all
                .Where(i => words.All(w => i.SearchText.Contains(w, StringComparison.Ordinal)))
                .OrderBy(i => words.Length > 0 && Normalize(i.Title).StartsWith(normalizedQuery, StringComparison.Ordinal) ? 0 : 1)
                .ToList();

            Results.Clear();
            foreach (var m in matches) Results.Add(m);
            SelectedItem = Results.FirstOrDefault();
            OnPropertyChanged(nameof(HasNoResults));
        }

        /// <summary>Lower-case, diacritics removed (d-stroke becomes d), single spaces.</summary>
        public static string Normalize(string? text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var decomposed = text.ToLowerInvariant().Replace((char)0x0111, 'd') /* d-stroke has no combining-mark decomposition */.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(decomposed.Length);
            foreach (char c in decomposed)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
                sb.Append(char.IsWhiteSpace(c) ? ' ' : c);
            }
            return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
        }
    }
}
