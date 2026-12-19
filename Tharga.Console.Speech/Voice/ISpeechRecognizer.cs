using System;

namespace Tharga.Console.Voice;

/// <summary>
/// The speech recognizer the voice input listens through.
/// </summary>
internal interface ISpeechRecognizer
{
    /// <summary>
    /// Replaces what the recognizer listens for.
    /// </summary>
    void Load(VoiceGrammar grammar);

    /// <summary>
    /// Listens until something is recognised or the timeout passes. Returns the recognised text, or null.
    /// </summary>
    string Recognize(TimeSpan timeout);
}
