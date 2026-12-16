using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Consoles.Base
{
    public abstract class ConsoleBase : IConsole
    {
        // The tag on text that was written to System.Console.
        internal const string InterceptTag = "Intercept";

        // The key in _tagLocalLocation for the open line of output that has no tag.
        private const string NoTag = "";

        internal readonly IConsoleManager ConsoleManager;
        internal InputLayout InputLayout { get; } = new InputLayout();
        private readonly List<OutputLevel> _mutedTypes = new List<OutputLevel>();
        private readonly CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();

        // Where the text ends on each line that can be continued: one line per tag, and the open line of output without a tag.
        // A line that is filled to the buffer width ends at Left = BufferWidth; the next character goes on the line below.
        private Dictionary<string, Location> _tagLocalLocation = new Dictionary<string, Location>();

        protected ConsoleBase(IConsoleManager consoleManager)
        {
            ConsoleManager = consoleManager;
            ConsoleManager.Intercept(this);

            if (Instance.Console == null)
            {
                Instance.Setup(this, _cancellationTokenSource.Token);
            }
        }

        public event EventHandler<PushBufferDownEventArgs> PushBufferDownEvent;
        public event EventHandler<LinesInsertedEventArgs> LinesInsertedEvent;
        public event EventHandler<KeyReadEventArgs> KeyReadEvent;
        protected event EventHandler<EventArgs> DisposeEvent;

        public int CursorLeft => ConsoleManager.CursorLeft;
        public int CursorTop => ConsoleManager.CursorTop;
        public int BufferWidth => ConsoleManager.BufferWidth;
        public int BufferHeight => ConsoleManager.BufferHeight;

        public virtual void Attach(CommandEngine commandEngine)
        {
        }

        public virtual void Attach(IRootCommand command)
        {
        }

        public void Close()
        {
            _cancellationTokenSource.Cancel();
        }

        public virtual ConsoleKeyInfo ReadKey(CancellationToken cancellationToken)
        {
            var consoleKeyInfo = ConsoleManager.KeyInputEngine.ReadKey(cancellationToken);
            OnKeyReadEvent(new KeyReadEventArgs(consoleKeyInfo));
            return consoleKeyInfo;
        }

        public void MoveBufferArea(int sourceLeft, int sourceTop, int sourceWidth, int sourceHeight, int targetLeft, int targetTop)
        {
            ConsoleManager.MoveBufferArea(sourceLeft, sourceTop, sourceWidth, sourceHeight, targetLeft, targetTop);
        }

        public void SetCursorPosition(int left, int top)
        {
            ConsoleManager.SetCursorPosition(left, top);
        }

        // A prompt or a query starts. It continues on the line the cursor is on, so that line is no longer open for output.
        internal virtual void BeginInput()
        {
            lock (CommandEngine.SyncRoot)
            {
                if (IsOpenLineAtCursor()) _tagLocalLocation.Remove(NoTag);
                InputLayout.IsActive = true;
            }
        }

        // The entry is finished. What is written next goes below it, not on a line that was left open above it.
        internal virtual void EndInput()
        {
            lock (CommandEngine.SyncRoot)
            {
                InputLayout.IsActive = false;
                _tagLocalLocation.Remove(NoTag);
                _tagLocalLocation.Remove(InterceptTag);
            }
        }

        // Writes at the cursor without moving the input buffer.
        private void Write(string value, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            ColorManager(level, textColor, textBackgroundColor, () => WriteEx(value));
        }

        private void LineFeed()
        {
            var atLastLine = IsCursorOnLastLine();
            ConsoleManager?.WriteLine(null);
            if (atLastLine) ShiftTaggedLines(1);
        }

        // Writes whole lines above the input buffer, which is pushed down.
        private void WriteLine(string value, OutputLevel level = OutputLevel.Default, ConsoleColor? textColor = null, ConsoleColor? textBackgroundColor = null)
        {
            if (IsOpenLineAtCursor()) LineFeed();

            var linesToInsert = GetLineCount(value);
            var inputBufferLines = InputLayout.CurrentBufferLineCount;
            var intCursorLineOffset = MoveCursorUp();
            var cursorLocation = MoveInputBufferDown(linesToInsert, inputBufferLines);

            //NOTE: At this point, the buffer is moved down. The cursor is ready to output the 'value' to be written.
            //When done the buffer (ie '> ') should still be visible, and the cursor should be moved in position

            ColorManager(level, textColor, textBackgroundColor, () =>
            {
                var corr = 0;
                var t1 = CursorTop; //NOTE: The actual cursor location after insert... should normally be one line above the input buffer location, but if the output is exactly the sise of the width, then the buffer would have beend moved down one line too low. In this case the buffer should not moved vertically. This is calculated by the corr value.
                try
                {
                    WriteLineEx(value, level);
                    corr = CursorTop - t1 - linesToInsert;
                }
                finally
                {
                    RestoreCursor(cursorLocation.Left, intCursorLineOffset - corr);
                    OnLinesInsertedEvent(linesToInsert);
                }
            });
        }

        private void ColorManager(OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor, Action action)
        {
            var defaultColor = ConsoleColor.White;
            var defaultBack = ConsoleColor.Black;
            if (textColor == null || textBackgroundColor == null)
            {
                var dk = GetConsoleColor(level);
                if (textColor == null)
                    textColor = dk.Item1;
                if (textBackgroundColor == null)
                    textBackgroundColor = dk.Item2;
            }

            if (textColor != null)
            {
                defaultColor = ConsoleManager.ForegroundColor;
                ConsoleManager.ForegroundColor = textColor.Value;
            }

            if (textBackgroundColor != null)
            {
                defaultBack = ConsoleManager.BackgroundColor;
                ConsoleManager.BackgroundColor = textBackgroundColor.Value;
            }

            try
            {
                action();
            }
            finally
            {
                if (textColor != null)
                {
                    ConsoleManager.ForegroundColor = defaultColor;
                }
                if (textBackgroundColor != null)
                {
                    ConsoleManager.BackgroundColor = defaultBack;
                }
            }
        }

        public void Clear()
        {
            _tagLocalLocation = new Dictionary<string, Location>();
            ConsoleManager.Clear();
        }

        public virtual void Initiate(IEnumerable<string> commandKeys)
        {
        }

        // Applies colours, title, splash screen and assembly info. Shared by the consoles that take a configuration.
        internal void ApplyConfiguration(IConsoleConfiguration consoleConfiguration)
        {
            SetColor(consoleConfiguration);
            UpdateTitle(consoleConfiguration);
            ShowSplashScreen(consoleConfiguration);
            ShowAssemblyInfo(consoleConfiguration);
        }

        private void SetColor(IConsoleConfiguration consoleConfiguration)
        {
            if (ConsoleManager.BackgroundColor == consoleConfiguration.BackgroundColor && ConsoleManager.ForegroundColor == consoleConfiguration.DefaultTextColor) return;

            ConsoleManager.BackgroundColor = consoleConfiguration.BackgroundColor;
            ConsoleManager.ForegroundColor = consoleConfiguration.DefaultTextColor;
            ConsoleManager.Clear();
        }

        private void UpdateTitle(IConsoleConfiguration consoleConfiguration)
        {
            try
            {
                ConsoleManager.Title = consoleConfiguration.Title ?? AssemblyHelper.GetAssemblyInfo() ?? "Tharga Console";
            }
            catch (IOException exception)
            {
                Trace.TraceError($"Cannot set console title. {exception.Message}");
            }
        }

        private void ShowSplashScreen(IConsoleConfiguration consoleConfiguration)
        {
            if (string.IsNullOrEmpty(consoleConfiguration.SplashScreen))
                return;

            Output(new WriteEventArgs(consoleConfiguration.SplashScreen));
        }

        private void ShowAssemblyInfo(IConsoleConfiguration consoleConfiguration)
        {
            if (consoleConfiguration.ShowAssemblyInfo)
            {
                var info = AssemblyHelper.GetAssemblyInfo();
                if (!string.IsNullOrEmpty(info))
                {
                    Output(new WriteEventArgs(info));
                }
            }
        }

        public event EventHandler<LineWrittenEventArgs> LineWrittenEvent;

        protected virtual void OnPushBufferDownEvent(int lineCount)
        {
            PushBufferDownEvent?.Invoke(this, new PushBufferDownEventArgs(lineCount));
        }

        protected virtual void OnLinesInsertedEvent(int lineCount)
        {
            LinesInsertedEvent?.Invoke(this, new LinesInsertedEventArgs(lineCount));
        }

        internal virtual void OnLineWrittenEvent(LineWrittenEventArgs e)
        {
            LineWrittenEvent?.Invoke(this, e);
        }

        protected virtual void OnKeyReadEvent(KeyReadEventArgs e)
        {
            KeyReadEvent?.Invoke(this, e);
        }

        private void WriteEx(string value)
        {
            EnsureReadableColors();
            ConsoleManager?.Write(value);
        }

        private void EnsureReadableColors()
        {
            if (ConsoleManager.ForegroundColor == ConsoleManager.BackgroundColor)
            {
                ConsoleManager.ForegroundColor = ConsoleManager.ForegroundColor != ConsoleColor.Black ? ConsoleColor.Black : ConsoleColor.White;
            }
        }

        protected internal virtual Location WriteLineEx(string value, OutputLevel level)
        {
            EnsureReadableColors();

            var lines = value.Split('\n');
            var endOfTextLocation = new Location(CursorLeft, CursorTop);
            foreach (var line in lines)
            {
                var r = line.Length % BufferWidth;
                if (r == 0)
                {
                    if (string.IsNullOrEmpty(line))
                    {
                        ConsoleManager?.WriteLine(line);
                    }
                    else
                    {
                        ConsoleManager?.Write(line);
                        endOfTextLocation = new Location(CursorLeft, CursorTop);
                    }
                }
                else
                {
                    ConsoleManager?.WriteLine(line);
                }
            }
            OnLineWrittenEvent(new LineWrittenEventArgs(value, level));
            return endOfTextLocation;
        }

        private bool IsCursorOnLastLine()
        {
            try
            {
                return CursorTop == BufferHeight - 1;
            }
            catch (IOException)
            {
                return false;
            }
        }

        // The remembered location of a tagged line moves up with the screen when it scrolls. A line that has scrolled out of the buffer is forgotten.
        private void ShiftTaggedLines(int lines)
        {
            if (lines <= 0 || _tagLocalLocation.Count == 0) return;

            _tagLocalLocation = _tagLocalLocation
                .Where(x => x.Value.Top >= lines)
                .ToDictionary(x => x.Key, x => new Location(x.Value.Left, x.Value.Top - lines));
        }

        private int MoveCursorUp()
        {
            try
            {
                var intCursorLineOffset = InputLayout.CursorLineOffset;
                SetCursorPosition(CursorLeft, CursorTop - intCursorLineOffset);
                return intCursorLineOffset;
            }
            catch (IOException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
                return 0;
            }
        }

        private int GetLineCount(string value)
        {
            try
            {
                if (string.IsNullOrEmpty(value))
                    return 1;

                var lns = value.Split('\n');
                var l = 0;
                foreach (var ln in lns)
                {
                    l += (int)Math.Ceiling(((decimal)ln.Length + 1) / BufferWidth);
                    if (ln.Length % BufferWidth == 0 && !string.IsNullOrEmpty(ln))
                        l--;
                }

                return l;
            }
            catch (IOException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
                return 0;
            }
            catch (DivideByZeroException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
                return 1;
            }
        }

        private void RestoreCursor(int cursorLeft, int intCursorLineOffset)
        {
            try
            {
                SetCursorPosition(cursorLeft, CursorTop + intCursorLineOffset);
            }
            catch (IOException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
            }
        }

        private Location MoveInputBufferDown(int linesToInsert, int inputBufferLines)
        {
            try
            {
                var cursorLeft = CursorLeft;
                var cursorTop = CursorTop;

                if (inputBufferLines + CursorTop + linesToInsert > ConsoleManager.BufferHeight)
                {
                    SetCursorPosition(BufferWidth - 1, BufferHeight - 1);
                    var cursorMovement = CursorTop - cursorTop;
                    var linesNeeded = inputBufferLines + CursorTop + linesToInsert - ConsoleManager.BufferHeight - cursorMovement;
                    for (var i = 0; i < linesNeeded; i++)
                        ConsoleManager?.WriteLine(null);
                    ShiftTaggedLines(linesNeeded);

                    // The screen has scrolled: the input buffer starts linesToInsert lines above its place on the last lines.
                    MoveBufferArea(0, CursorTop - inputBufferLines - linesToInsert + 1, BufferWidth, inputBufferLines, 0, CursorTop - inputBufferLines + 1);
                    SetCursorPosition(0, CursorTop - inputBufferLines - linesToInsert + 1);
                }
                else
                {
                    MoveBufferArea(0, CursorTop, BufferWidth, inputBufferLines, 0, CursorTop + linesToInsert);
                    SetCursorPosition(0, CursorTop);
                }

                return new Location(cursorLeft, cursorTop);
            }
            catch (IOException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
                return new Location(0, 0);
            }
        }

        public void OutputError(string message)
        {
            Output(new WriteEventArgs(message, OutputLevel.Error));
        }

        public void OutputDefault(string message)
        {
            Output(new WriteEventArgs(message));
        }

        public void OutputWarning(string message)
        {
            Output(new WriteEventArgs(message, OutputLevel.Warning));
        }

        public void OutputInformation(string message)
        {
            Output(new WriteEventArgs(message, OutputLevel.Information));
        }

        public void OutputEvent(string message)
        {
            Output(new WriteEventArgs(message, OutputLevel.Event));
        }

        public void OutputHelp(string message)
        {
            Output(new WriteEventArgs(message, OutputLevel.Help));
        }

        public virtual void Output(string message, OutputLevel outputLevel)
        {
	        Output(new WriteEventArgs(message, outputLevel));
		}

		public virtual void Output(IOutput output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output), "No output parameter provided.");

            if (_mutedTypes?.Contains(output.OutputLevel) ?? false) return;

            var textColor = output.TextColor; // ?? ConsoleColor.White;
            var textBackgroundColor = output.TextBackgroundColor;
            var tag = output.Tag ?? string.Empty;
            var outputLevel = output.OutputLevel;
            var message = output.TrunkateSingleLine ? (output.Message?.Truncate(BufferWidth) ?? string.Empty) : output.Message;

            lock (CommandEngine.SyncRoot)
            {
                if (output is InputEcho)
                {
                    if (output.LineFeed)
                        LineFeed();
                    else
                        Write(message, outputLevel, textColor, textBackgroundColor);
                }
                else if (output.LineFeed)
                {
                    OutputLine(tag, message, outputLevel, textColor, textBackgroundColor);
                }
                else
                {
                    OutputPartial(tag, message, outputLevel, textColor, textBackgroundColor);
                }
            }
        }

        // A line feed ends the line for output without a tag and for text from System.Console. A tagged line can still be continued after it.
        private static bool IsLineEndedByLineFeed(string tag)
        {
            return tag == NoTag || tag == InterceptTag;
        }

        private void OutputLine(string tag, string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            if (!IsLineEndedByLineFeed(tag))
            {
                StartLine(tag, message ?? string.Empty, level, textColor, textBackgroundColor);
            }
            else if (_tagLocalLocation.ContainsKey(tag))
            {
                CompleteLine(tag, message ?? string.Empty, level, textColor, textBackgroundColor);
            }
            else if (message == null && !InputLayout.IsActive)
            {
                LineFeed();
            }
            else
            {
                WriteLine(message ?? string.Empty, level, textColor, textBackgroundColor);
            }
        }

        private void OutputPartial(string tag, string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var isOpen = _tagLocalLocation.ContainsKey(tag);
            if (string.IsNullOrEmpty(message) && (isOpen || IsLineEndedByLineFeed(tag))) return;

            if (tag == NoTag && !InputLayout.IsActive && (!isOpen || IsOpenLineAtCursor()))
                WriteOpenLineAtCursor(message, level, textColor, textBackgroundColor);
            else if (isOpen)
                ContinueLine(tag, message, level, textColor, textBackgroundColor);
            else
                StartLine(tag, message ?? string.Empty, level, textColor, textBackgroundColor);
        }

        // With no prompt to protect, output without a tag is written where the cursor is and leaves the cursor after the text.
        private void WriteOpenLineAtCursor(string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            _tagLocalLocation.Remove(NoTag);
            var end = GetEnd(new Location(CursorLeft, CursorTop), message);
            Write(message, level, textColor, textBackgroundColor);
            ShiftTaggedLines(end.Top - BufferHeight + 1);
            if (CursorLeft > 0) _tagLocalLocation[NoTag] = new Location(CursorLeft, CursorTop);
        }

        private bool IsOpenLineAtCursor()
        {
            return !InputLayout.IsActive && _tagLocalLocation.TryGetValue(NoTag, out var location) && location.Left == CursorLeft && location.Top == CursorTop;
        }

        // Writes the text above the input buffer and remembers where it ends.
        private void StartLine(string tag, string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            WriteLine(message, level, textColor, textBackgroundColor);
            _tagLocalLocation[tag] = new Location(GetEnd(new Location(0, 0), message).Left, GetInputTop() - 1);
        }

        // Writes the text after what is already on the line, wherever the line is now. Lines below it are pushed down when it wraps.
        private void ContinueLine(string tag, string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var location = _tagLocalLocation[tag];
            var linesToInsert = GetEnd(location, message).Top - location.Top;
            if (linesToInsert > 0)
            {
                InsertLinesBelow(tag, linesToInsert);
                if (!_tagLocalLocation.TryGetValue(tag, out location))
                {
                    // The line scrolled out of the buffer to make room.
                    StartLine(tag, message, level, textColor, textBackgroundColor);
                    return;
                }
            }

            var cursor = new Location(CursorLeft, CursorTop);
            ColorManager(level, textColor, textBackgroundColor, () => _tagLocalLocation[tag] = WriteAt(location, message));
            SetCursorPosition(cursor.Left, cursor.Top);
        }

        // Continues the open line with the first line of the message. The rest is written as lines of its own.
        private void CompleteLine(string tag, string message, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var lines = message.Split(new[] { '\n' }, 2);
            OutputPartial(tag, lines[0], level, textColor, textBackgroundColor);
            if (tag == NoTag && IsOpenLineAtCursor()) LineFeed();
            _tagLocalLocation.Remove(tag);
            OnLineWrittenEvent(new LineWrittenEventArgs(lines[0], level));

            if (lines.Length > 1) WriteLine(lines[1], level, textColor, textBackgroundColor);
        }

        private Location WriteAt(Location location, string message)
        {
            foreach (var line in message.Split('\n').Select((text, index) => new { text, index }))
            {
                if (line.index > 0) location = new Location(0, location.Top + 1);
                if (line.text.Length == 0) continue;

                var start = location.Left < BufferWidth ? location : new Location(0, location.Top + 1);
                SetCursorPosition(start.Left, start.Top);
                WriteEx(line.text);

                // A control character, such as a carriage return, moves the cursor in its own way.
                location = line.text.Any(char.IsControl) ? new Location(CursorLeft, CursorTop) : GetEnd(location, line.text);
            }

            return location;
        }

        // Where the text ends when it is written from the start location.
        private Location GetEnd(Location start, string message)
        {
            var width = BufferWidth;
            if (width <= 0 || string.IsNullOrEmpty(message)) return start;

            var left = start.Left;
            var top = start.Top;
            foreach (var line in message.Split('\n').Select((text, index) => new { text, index }))
            {
                if (line.index > 0)
                {
                    left = 0;
                    top++;
                }

                if (line.text.Length == 0) continue;

                var last = left + line.text.Length - 1;
                top += last / width;
                left = last % width + 1;
            }

            return new Location(left, top);
        }

        // The first line of the input buffer, or the line of the cursor when there is none.
        private int GetInputTop()
        {
            return CursorTop - InputLayout.CursorLineOffset;
        }

        private void InsertLinesBelow(string tag, int lineCount)
        {
            for (var i = 0; i < lineCount; i++)
                WriteLine(string.Empty);

            if (!_tagLocalLocation.TryGetValue(tag, out var location)) return;

            // The free lines are directly above the input buffer. Move what is between the tagged line and them down.
            var top = location.Top + 1;
            var freeTop = GetInputTop() - lineCount;
            if (freeTop <= top) return;

            try
            {
                MoveBufferArea(0, top, BufferWidth, freeTop - top, 0, top + lineCount);
            }
            catch (IOException exception)
            {
                Trace.TraceError($"{exception.Message} @{exception.StackTrace}");
                return;
            }

            _tagLocalLocation = _tagLocalLocation.ToDictionary(x => x.Key, x => x.Value.Top >= top && x.Value.Top < freeTop ? new Location(x.Value.Left, x.Value.Top + lineCount) : x.Value);
        }

        public void OutputError(Exception exception, bool includeStackTrace = false, string prefix = null)
        {
            OutputError(exception.ToFormattedString(includeStackTrace, prefix));
        }

        public void OutputTable(IEnumerable<IEnumerable<string>> data)
        {
            OutputInformation(data.ToFormattedString());
        }

        public void OutputTable(IEnumerable<string> title, IEnumerable<IEnumerable<string>> data)
        {
            OutputTable(new[] { title }.Union(data));
        }

        protected internal Tuple<ConsoleColor?, ConsoleColor?> GetConsoleColor(OutputLevel outputLevel)
        {
            switch (outputLevel)
            {
                case OutputLevel.Default:
                    return new Tuple<ConsoleColor?, ConsoleColor?>(null, null);
                case OutputLevel.Information:
                    return GetConsoleColor(ConsoleColor.Green, null);
                case OutputLevel.Warning:
                    return GetConsoleColor(ConsoleColor.Yellow, null);
                case OutputLevel.Error:
                    return GetConsoleColor(ConsoleColor.Red, null);
                case OutputLevel.Event:
                    return GetConsoleColor(ConsoleColor.Cyan, null);
                case OutputLevel.Help:
                    return GetConsoleColor(ConsoleColor.Magenta, null);
                case OutputLevel.Title:
                    return GetConsoleColor(ConsoleColor.DarkCyan, null);
                default:
                    return new Tuple<ConsoleColor?, ConsoleColor?>(null, null);
            }
        }

        private static Tuple<ConsoleColor?, ConsoleColor?> GetConsoleColor(ConsoleColor defaultColor, ConsoleColor? defaultTextBackgroundColor)
        {
            return new Tuple<ConsoleColor?, ConsoleColor?>(defaultColor, defaultTextBackgroundColor);
        }

        public void Dispose()
        {
            DisposeEvent?.Invoke(this, new EventArgs());
            ConsoleManager?.Dispose();
        }

        public void Mute(OutputLevel type)
        {
            OutputInformation($"{type}s are now muted. Type 'scr unmute {type}' to show messages.");
            _mutedTypes.Add(type);
        }

        public void Unmute(OutputLevel type)
        {
            _mutedTypes.Remove(type);
        }

        protected internal virtual void Reset()
        {
        }

        protected internal virtual string GetInfo()
        {
            return "There is no info for this console type.";
        }

        protected internal virtual string SavePosition()
        {
            return "Save position is not implemented for this console type.";
        }
    }
}