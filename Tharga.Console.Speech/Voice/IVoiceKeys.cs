using System;
using Tharga.Console.Helpers;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Voice;

/// <summary>
/// Hands what was said to the input, as if it had been typed.
/// </summary>
internal interface IVoiceKeys
{
    /// <summary>
    /// Types the text and presses Enter.
    /// </summary>
    void Enter(string text);

    /// <summary>
    /// Presses a single key.
    /// </summary>
    void Press(ConsoleKey key);
}

internal sealed class KeyInputEngineVoiceKeys : IVoiceKeys
{
    private readonly IKeyInputEngine _keyInputEngine;

    public KeyInputEngineVoiceKeys(IKeyInputEngine keyInputEngine)
    {
        _keyInputEngine = keyInputEngine;
    }

    public void Enter(string text)
    {
        _keyInputEngine.Feed(text);
    }

    public void Press(ConsoleKey key)
    {
        (_keyInputEngine as KeyInputEngine)?.Press(new ConsoleKeyInfo(KeyChar(key), key, false, false, false));
    }

    private static char KeyChar(ConsoleKey key)
    {
        switch (key)
        {
            case ConsoleKey.Tab:
                return '\t';
            case ConsoleKey.Escape:
                return (char)27;
            default:
                return '\0';
        }
    }
}
