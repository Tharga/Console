using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Tharga.Console.Consoles.Base;
using Tharga.Console.Helpers;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Consoles
{
    public class AggregateConsole : ConsoleBase
    {
        private readonly ConsoleBase[] _consoles;
        private readonly ConsoleBase _mainConsole;

        public AggregateConsole(ConsoleBase mainConsole, params ConsoleBase[] consoles)
            : this(new ConsoleManager(System.Console.Out), mainConsole, consoles)
        {
        }

        public AggregateConsole(IConsoleManager consoleManager, ConsoleBase mainConsole, params ConsoleBase[] consoles)
            : base(consoleManager)
        {
            _mainConsole = mainConsole;
            _consoles = consoles;
        }

        public override ConsoleKeyInfo ReadKey(CancellationToken cancellationToken)
        {
            return _mainConsole.ReadKey(cancellationToken);
        }

        public override void Initiate(IEnumerable<string> commandKeys)
        {
            var enumerable = commandKeys as string[] ?? commandKeys.ToArray();
            foreach (var console in _consoles)
                console.Initiate(enumerable);
        }

        internal override void BeginInput()
        {
            base.BeginInput();
            foreach (var console in _consoles)
                console.BeginInput();
        }

        internal override void EndInput()
        {
            foreach (var console in _consoles)
                console.EndInput();
            base.EndInput();
        }

        public override void Output(IOutput output)
        {
            foreach (var console in _consoles)
                console.Output(output);
        }
    }
}