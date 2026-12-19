using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tharga.Console.Entities;

namespace Tharga.Console.Voice;

/// <summary>
/// Listens for speech and hands it to the input: commands at the prompt, option words, Tab, Cancel and Escape during a query with options,
/// and any words during a query for free text. The grammar follows what the input is reading.
/// </summary>
internal sealed class VoiceInput
{
    internal static readonly TimeSpan ListenInterval = TimeSpan.FromSeconds(1);

    private readonly ISpeechRecognizer _recognizer;
    private readonly IVoiceKeys _keys;
    private readonly Func<IEnumerable<string>> _commands;
    private readonly Func<bool> _isListening;
    private readonly Action<string> _recognized;
    private volatile InputState _state = InputState.None;

    public VoiceInput(ISpeechRecognizer recognizer, IVoiceKeys keys, Func<IEnumerable<string>> commands, Func<bool> isListening = null, Action<string> recognized = null)
    {
        _recognizer = recognizer ?? throw new ArgumentNullException(nameof(recognizer));
        _keys = keys ?? throw new ArgumentNullException(nameof(keys));
        _commands = commands;
        _isListening = isListening ?? (() => true);
        _recognized = recognized;
    }

    public InputState State
    {
        get => _state;
        set => _state = value ?? InputState.None;
    }

    /// <summary>
    /// Listens until the token is cancelled. What was recognised is handled before listening again, so the console does not listen while it answers.
    /// </summary>
    public void Run(CancellationToken cancellationToken)
    {
        InputState loadedFor = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            var state = State;
            if (!ReferenceEquals(state, loadedFor))
            {
                _recognizer.Load(VoiceGrammar.For(state, _commands));
                loadedFor = state;
            }

            var text = _recognizer.Recognize(ListenInterval);
            if (cancellationToken.IsCancellationRequested) break;
            if (string.IsNullOrWhiteSpace(text) || !_isListening()) continue;

            Handle(text);
        }
    }

    internal void Handle(string text)
    {
        var kind = State.Kind;
        if (kind == InputKind.Options || kind == InputKind.Free)
        {
            if (VoiceGrammar.EscapeWords.Any(x => string.Equals(x, text, StringComparison.InvariantCultureIgnoreCase)))
            {
                _keys.Press(ConsoleKey.Escape);
                _recognized?.Invoke(text);
                return;
            }

            if (kind == InputKind.Options && string.Equals(VoiceGrammar.Tab, text, StringComparison.InvariantCultureIgnoreCase))
            {
                _keys.Press(ConsoleKey.Tab);
                _recognized?.Invoke(text);
                return;
            }
        }

        _keys.Enter(text);
        _recognized?.Invoke(text);
    }
}
