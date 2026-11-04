using System;
using System.Windows.Data;
using System.Windows.Markup;

namespace QuickAudioSwitcher.Localization
{
    /// <summary>
    /// XAML: <c>Text="{loc:Tr Settings_Title}"</c>. Produces a one-way binding to <see cref="Loc"/>'s indexer,
    /// so the text updates live when the language changes.
    /// </summary>
    [MarkupExtensionReturnType(typeof(object))]
    public sealed class TrExtension : MarkupExtension
    {
        public TrExtension() { }
        public TrExtension(string key) { Key = key; }

        [ConstructorArgument("key")]
        public string Key { get; set; } = "";

        /// <summary>Optional composite format applied to the localized string, e.g. "{0}:".</summary>
        public string? StringFormat { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            var binding = new Binding($"[{Key}]")
            {
                Source = Loc.Instance,
                Mode = BindingMode.OneWay,
            };
            if (!string.IsNullOrEmpty(StringFormat)) binding.StringFormat = StringFormat;
            return binding.ProvideValue(serviceProvider);
        }
    }
}
