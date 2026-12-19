using System.Threading;

namespace Tharga.Console.Interfaces
{
    /// <summary>
    /// A console that takes input from another source than the keyboard, such as a microphone.
    /// The command engine starts it when the engine starts and stops it when the engine stops.
    /// </summary>
    public interface IListeningConsole
    {
        /// <summary>
        /// Starts listening for the commands of <paramref name="rootCommand"/>.
        /// </summary>
        /// <param name="rootCommand">The root command, whose command tree says what to listen for.</param>
        /// <param name="stopToken">Cancelled when the command engine stops. Listening stops then.</param>
        void StartListening(IRootCommand rootCommand, CancellationToken stopToken);
    }
}
