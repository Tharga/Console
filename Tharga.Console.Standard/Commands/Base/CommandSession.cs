using System.Threading;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Commands.Base
{
    internal sealed class CommandSession
    {
        public CommandSession(CancellationToken cancellationToken, IInputManager inputManager)
        {
            CancellationToken = cancellationToken;
            InputManager = inputManager;
        }

        public CancellationToken CancellationToken { get; }
        public IInputManager InputManager { get; }
    }
}
