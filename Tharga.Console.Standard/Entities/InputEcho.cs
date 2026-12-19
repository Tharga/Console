namespace Tharga.Console.Entities
{
    /// <summary>
    /// Text the input writes itself, at the cursor: the prompt, typed characters, recalled entries and the line feed that ends an entry.
    /// All other output is laid out above the input instead.
    /// </summary>
    internal sealed class InputEcho : WriteEventArgs
    {
        public InputEcho(string text, bool lineFeed = false)
            : base(text, OutputLevel.Default, lineFeed: lineFeed)
        {
        }
    }
}
