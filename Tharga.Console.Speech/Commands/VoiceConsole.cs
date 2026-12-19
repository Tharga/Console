using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Tharga.Console.Consoles;
using Tharga.Console.Interfaces;
using Tharga.Console.Voice;

namespace Tharga.Console.Commands;

/// <summary>
/// A <see cref="ClientConsole"/> that also takes voice input. Say a command at the prompt. During a query with options, say an option,
/// or Tab, Cancel or Escape. During a query for free text, say the text, or Cancel or Escape. Windows only.
/// </summary>
public class VoiceConsole : ClientConsole, IListeningConsole
{
    private readonly VoiceConsoleConfiguration _consoleConfiguration;
    private readonly CancellationTokenSource _disposed = new();
    private IRootCommand _rootCommand;
    private VoiceInput _voiceInput;

    public VoiceConsole(VoiceConsoleConfiguration consoleConfiguration = null)
        : base(consoleConfiguration)
    {
        _consoleConfiguration = consoleConfiguration ?? new VoiceConsoleConfiguration();
        InputStateChanged += (_, state) =>
        {
            var voiceInput = _voiceInput;
            if (voiceInput != null) voiceInput.State = state;
        };
        DisposeEvent += (_, _) => _disposed.Cancel();
    }

    /// <summary>
    /// Starts listening for the commands of <paramref name="rootCommand"/>. The command engine calls this when it starts.
    /// Listening stops when the command engine stops or the console is disposed.
    /// </summary>
    public void StartListening(IRootCommand rootCommand, CancellationToken stopToken)
    {
        if (_voiceInput != null || rootCommand == null) return;
        _rootCommand = rootCommand;

        SystemSpeechRecognizer recognizer;
        try
        {
            recognizer = new SystemSpeechRecognizer();
        }
        catch (Exception exception)
        {
            OutputError(exception);
            return;
        }

        var speechOutput = _consoleConfiguration.UseOutputSound ? new SystemSpeechOutput() : null;
        _voiceInput = new VoiceInput(recognizer, new KeyInputEngineVoiceKeys(ConsoleManager.KeyInputEngine), GetCommands, IsListening, text => speechOutput?.Speak(text));

        var listening = CancellationTokenSource.CreateLinkedTokenSource(stopToken, _disposed.Token);
        Task.Run(() =>
        {
            try
            {
                _voiceInput.Run(listening.Token);
            }
            catch (Exception exception) when (!listening.IsCancellationRequested)
            {
                OutputError(exception);
            }
            finally
            {
                recognizer.Dispose();
                speechOutput?.Dispose();
                listening.Dispose();
            }
        });
    }

    private IEnumerable<string> GetCommands()
    {
        return new[] { "help" }.Union(GetCommands(_rootCommand?.SubCommands));
    }

    private bool IsListening()
    {
        return !_consoleConfiguration.OnlyActiveWhenInFocus || ApplicationIsActivated();
    }

    private static IEnumerable<string> GetCommands(IEnumerable<ICommand> commands)
    {
        if (commands == null) yield break;
        foreach (var cmd in commands)
        {
            var cmt = cmd as IContainerCommand;
            var subs = GetCommands(cmt?.SubCommands).ToArray();

            foreach (var name in cmd.Names)
            {
                yield return name;
                yield return name + " help";

                foreach (var sub in subs)
                {
                    yield return name + " " + sub;
                }
            }
        }
    }

    private static bool ApplicationIsActivated()
    {
        var activatedHandle = GetForegroundWindow();
        if (activatedHandle == IntPtr.Zero)
        {
            return false;
        }

        var procId = Process.GetCurrentProcess();
        GetWindowThreadProcessId(activatedHandle, out var activeProcId);
        return activeProcId == procId.Id;
    }

    #region User32

    [DllImport("user32.dll", CharSet = CharSet.Auto, ExactSpelling = true)]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll", CharSet = CharSet.Auto, SetLastError = true)]
    private static extern int GetWindowThreadProcessId(IntPtr handle, out int processId);

    #endregion
}
