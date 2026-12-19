using System;
using System.Linq;
using System.Speech.Recognition;
using System.Speech.Synthesis;

namespace Tharga.Console.Voice;

internal sealed class SystemSpeechRecognizer : ISpeechRecognizer, IDisposable
{
    private readonly SpeechRecognitionEngine _engine = new();

    public SystemSpeechRecognizer()
    {
        _engine.SetInputToDefaultAudioDevice();
    }

    public void Load(VoiceGrammar grammar)
    {
        _engine.UnloadAllGrammars();
        if (grammar.Phrases.Count > 0) _engine.LoadGrammar(new Grammar(new GrammarBuilder(new Choices(grammar.Phrases.ToArray()))));
        if (grammar.Dictation) _engine.LoadGrammar(new DictationGrammar());
    }

    public string Recognize(TimeSpan timeout)
    {
        return _engine.Recognize(timeout)?.Text;
    }

    public void Dispose()
    {
        _engine.Dispose();
    }
}

internal sealed class SystemSpeechOutput : IDisposable
{
    private readonly SpeechSynthesizer _synthesizer = new();

    public void Speak(string text)
    {
        _synthesizer.Speak(text);
    }

    public void Dispose()
    {
        _synthesizer.Dispose();
    }
}
