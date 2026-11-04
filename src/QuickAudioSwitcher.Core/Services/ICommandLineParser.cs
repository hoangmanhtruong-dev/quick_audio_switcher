using System;
using QuickAudioSwitcher.Core.Models;

namespace QuickAudioSwitcher.Core.Services
{
    public interface ICommandLineParser
    {
        /// <summary>
        /// Parses an array of command-line arguments into a strongly typed CliCommand.
        /// If args is null or empty, returns ShowFlyoutCommand for single-instance wake behavior.
        /// If args contains a single qas:// URI, automatically delegates to ParseUri.
        /// </summary>
        CliCommand Parse(string[]? args);

        /// <summary>
        /// Parses a raw command line string into a strongly typed CliCommand.
        /// Handles quotes and whitespace splitting appropriately.
        /// </summary>
        CliCommand Parse(string commandLine);

        /// <summary>
        /// Parses a System.Uri into a strongly typed CliCommand.
        /// </summary>
        CliCommand ParseUri(Uri uri);

        /// <summary>
        /// Parses a raw URI string into a strongly typed CliCommand.
        /// Tolerates both hierarchical (qas://...) and opaque (qas:...) forms.
        /// </summary>
        CliCommand ParseUri(string uriString);

        /// <summary>
        /// Returns formatted help documentation for all commands or a specific command topic.
        /// </summary>
        string GetHelpText(string? command = null);

        /// <summary>
        /// Returns version and build metadata string.
        /// </summary>
        string GetVersionText();
    }
}
