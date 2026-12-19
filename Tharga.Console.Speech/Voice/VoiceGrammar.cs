using System;
using System.Collections.Generic;
using System.Linq;
using Tharga.Console.Entities;

namespace Tharga.Console.Voice;

/// <summary>
/// What the recognizer listens for: a fixed set of phrases, and free dictation when the input accepts any text.
/// </summary>
internal sealed class VoiceGrammar
{
    internal const string Tab = "Tab";
    internal static readonly string[] EscapeWords = { "Cancel", "Escape" };

    private VoiceGrammar(IEnumerable<string> phrases, bool dictation)
    {
        Phrases = phrases.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.InvariantCultureIgnoreCase).ToArray();
        Dictation = dictation;
    }

    public IReadOnlyList<string> Phrases { get; }
    public bool Dictation { get; }

    /// <summary>
    /// The command names at the prompt (and while no input is read), the option words plus Tab, Cancel and Escape during a query with options,
    /// and free dictation plus Cancel and Escape during a query for free text.
    /// </summary>
    public static VoiceGrammar For(InputState state, Func<IEnumerable<string>> commands)
    {
        switch (state.Kind)
        {
            case InputKind.Options:
                return new VoiceGrammar(state.Options.Concat(new[] { Tab }).Concat(EscapeWords), false);
            case InputKind.Free:
                return new VoiceGrammar(EscapeWords, true);
            default:
                return new VoiceGrammar(commands?.Invoke() ?? Array.Empty<string>(), false);
        }
    }
}
