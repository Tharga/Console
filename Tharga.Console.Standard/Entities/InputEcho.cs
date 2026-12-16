namespace Tharga.Console.Entities
{
    // Text that belongs to the entry itself: the prompt, what is typed, and the line feeds around it. It is written at the cursor.
    // All other output is laid out above the entry. Not public: other consoles receive it as any other output.
    internal class InputEcho : WriteEventArgs
    {
        public InputEcho(string message)
            : base(message, lineFeed: message == null)
        {
        }

        public static InputEcho NewLine => new InputEcho(null);
    }
}
