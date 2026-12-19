using Tharga.Console.Entities;

namespace Tharga.Console.Commands;

public class VoiceConsoleConfiguration : ConsoleConfiguration
{
    /// <summary>
    /// Only act on speech while the console window has focus.
    /// </summary>
    public bool OnlyActiveWhenInFocus { get; set; }

    /// <summary>
    /// Say back what was recognised, so a command can be confirmed without looking. Off by default.
    /// The console does not listen while it speaks.
    /// </summary>
    public bool UseOutputSound { get; set; }
}
