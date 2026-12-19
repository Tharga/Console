using System;
using System.Threading;
using Tharga.Console.Entities;

namespace Tharga.Console.Interfaces
{
    public interface IConsole : IOutputConsole
    {
        event EventHandler<PushBufferDownEventArgs> PushBufferDownEvent;
        event EventHandler<LinesInsertedEventArgs> LinesInsertedEvent;
        int CursorLeft { get; }
        int CursorTop { get; }
        ConsoleKeyInfo ReadKey(CancellationToken cancellationToken);
        void Clear();
        void SetCursorPosition(int left, int top);
        void MoveBufferArea(int sourceLeft, int sourceTop, int sourceWidth, int sourceHeight, int targetLeft, int targetTop);
        [Obsolete(Constants.AttachObsoleteMessage)]
        void Attach(CommandEngine rootCommand);
        [Obsolete(Constants.AttachObsoleteMessage)]
        void Attach(IRootCommand rootCommand);
        void Close();
    }
}