using System;
using System.Collections.Generic;

namespace Tharga.Console.Entities
{
    internal enum InputKind
    {
        None,
        Prompt,
        Options,
        Free
    }

    /// <summary>
    /// What the input is reading right now: the command prompt, a query with options to choose from, free text, or nothing.
    /// </summary>
    internal sealed class InputState : EventArgs
    {
        public static readonly InputState None = new InputState(InputKind.None, Array.Empty<string>());

        public InputState(InputKind kind, IReadOnlyList<string> options)
        {
            Kind = kind;
            Options = options ?? Array.Empty<string>();
        }

        public InputKind Kind { get; }
        public IReadOnlyList<string> Options { get; }
    }
}
