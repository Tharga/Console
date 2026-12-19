using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Tharga.Console.Entities;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Helpers
{
    internal class TextWriterInterceptor : TextWriter
    {
        // `Null` and `CoreNewLine` used to be redeclared here with `new`, hiding
        // the TextWriter members of the same name. Neither was ever assigned, so
        // TextWriterInterceptor.Null was always null instead of TextWriter.Null,
        // and the shadowed CoreNewLine was dead. Nothing referenced either, so
        // they are gone and the inherited members apply.
        private readonly IConsole _console;
        private readonly IConsoleManager _consoleWriter;
        private readonly OutputLevel _outputLevel;
        private readonly string _tag;
        private bool _lineOpen;

        private const bool _writeLineFeed = false;

        // Installs itself as standard output, or as standard error when standardError is set.
        // What it receives is passed to the console; standard error at the error level.
        public TextWriterInterceptor(IConsoleManager consoleWriter, IConsole console, bool standardError = false)
        {
            _consoleWriter = consoleWriter;
            _console = console;
            _outputLevel = standardError ? OutputLevel.Error : OutputLevel.Default;
            _tag = standardError ? "InterceptError" : "Intercept";

            if (standardError)
                System.Console.SetError(this);
            else
                System.Console.SetOut(this);
        }

        public override Encoding Encoding => _consoleWriter.Encoding;

        public override string NewLine { get; set; }

        public override void WriteLine()
        {
            WriteStuff(string.Empty, true);
        }

        public override void WriteLine(string value)
        {
            WriteStuff(value, true);
        }

        public override void WriteLine(char value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(char[] buffer)
        {
            WriteStuff(new string(buffer), true);
        }

        public override void WriteLine(bool value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(char[] buffer, int index, int count)
        {
            WriteStuff(new string(buffer, index, count), true);
        }

        public override void WriteLine(int value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(uint value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(long value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(ulong value)
        {
            WriteStuff(value.ToString(), true);
        }

        public override void WriteLine(float value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), true);
        }

        public override void WriteLine(double value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), true);
        }

        public override void WriteLine(decimal value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), true);
        }

        public override void WriteLine(object value)
        {
            WriteStuff(value?.ToString(), true);
        }

        public override void WriteLine(string format, object arg0)
        {
            WriteStuff(string.Format(format, arg0), true);
        }

        public override void WriteLine(string format, object arg0, object arg1)
        {
            WriteStuff(string.Format(format, arg0, arg1), true);
        }

        public override void WriteLine(string format, object arg0, object arg1, object arg2)
        {
            WriteStuff(string.Format(format, arg0, arg1, arg2), true);
        }

        public override void WriteLine(string format, params object[] arg)
        {
            WriteStuff(string.Format(format, arg), true);
        }

        public override void Close()
        {
        }

        public override void Flush()
        {
        }

        public override Task FlushAsync()
        {
            return Task.Run(() => { Flush(); });
        }

        public override void Write(string value)
        {
            WriteStuff(value, _writeLineFeed);
        }

        public override void Write(decimal value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(double value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(float value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(object value)
        {
            WriteStuff(value?.ToString(), _writeLineFeed);
        }

        public override void Write(long value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(uint value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(int value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(bool value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(ulong value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(char[] buffer)
        {
            WriteStuff(new string(buffer), _writeLineFeed);
        }

        public override void Write(char value)
        {
            WriteStuff(value.ToString(CultureInfo.InvariantCulture), _writeLineFeed);
        }

        public override void Write(string format, object arg0)
        {
            WriteStuff(string.Format(format, arg0), _writeLineFeed);
        }

        public override void Write(string format, params object[] arg)
        {
            WriteStuff(string.Format(format, arg), _writeLineFeed);
        }

        public override void Write(string format, object arg0, object arg1)
        {
            WriteStuff(string.Format(format, arg0, arg1), _writeLineFeed);
        }

        public override void Write(char[] buffer, int index, int count)
        {
            WriteStuff(new string(buffer, index, count), _writeLineFeed);
        }

        public override void Write(string format, object arg0, object arg1, object arg2)
        {
            WriteStuff(string.Format(format, arg0, arg1, arg2), _writeLineFeed);
        }

        public override Task WriteAsync(char value)
        {
            return Task.Run(() => { Write(value); });
        }

        public override Task WriteAsync(string value)
        {
            return Task.Run(() => { Write(value); });
        }

        public override Task WriteAsync(char[] buffer, int index, int count)
        {
            return Task.Run(() => { Write(buffer, index, count); });
        }

        public override Task WriteLineAsync()
        {
            return Task.Run(() => { WriteLine(); });
        }

        public override Task WriteLineAsync(char value)
        {
            return Task.Run(() => { WriteLine(value); });
        }

        public override Task WriteLineAsync(string value)
        {
            return Task.Run(() => { WriteLine(value); });
        }

        public override Task WriteLineAsync(char[] buffer, int index, int count)
        {
            return Task.Run(() => { WriteLine(buffer, index, count); });
        }

        // As on a plain console, the next write continues where the previous one ended: a write leaves its line open, a write line ends it.
        private void WriteStuff(string value, bool lineFeed)
        {
            value = value ?? string.Empty;
            lock (CommandEngine.SyncRoot)
            {
                if (_lineOpen)
                    _console.Output(new WriteEventArgs(value, _outputLevel, lineFeed: false, tag: _tag));
                else if (lineFeed)
                    _console.Output(new WriteEventArgs(value, _outputLevel));
                else
                    _console.Output(new WriteEventArgs(value, _outputLevel, tag: _tag));

                _lineOpen = !lineFeed;
            }
        }
    }
}