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
        private const string OpenLineTag = "\0OpenLine";
        internal readonly IConsoleManager ConsoleManager;
        internal InputLayout InputLayout { get; } = new InputLayout();
        private readonly List<OutputLevel> _mutedTypes = new List<OutputLevel>();
        private readonly CancellationTokenSource _cancellationTokenSource = new CancellationTokenSource();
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
        internal event EventHandler<InputState> InputStateChanged;

        public int CursorLeft => ConsoleManager.CursorLeft;
        public int CursorTop => ConsoleManager.CursorTop;
        public int BufferWidth => ConsoleManager.BufferWidth;
        public int BufferHeight => ConsoleManager.BufferHeight;

        [Obsolete(Constants.AttachObsoleteMessage)]
        public virtual void Attach(CommandEngine commandEngine)
        {
        }

        [Obsolete(Constants.AttachObsoleteMessage)]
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

        private void WriteAtCursor(string value, bool lineFeed, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var atLastLine = lineFeed && IsCursorOnLastLine();
            ColorManager(level, textColor, textBackgroundColor, () => WriteRaw(value, lineFeed));
            if (atLastLine) ShiftTaggedLines(1);
        }

        private Location WriteAboveInput(string value, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var linesToInsert = GetLineCount(value);
            var inputBufferLines = InputLayout.CurrentBufferLineCount;
            var cursorLineOffset = MoveCursorUp();
            var cursorLocation = MoveInputBufferDown(linesToInsert, inputBufferLines);
            var endOfText = new Location(0, CursorTop).Move(ConsoleManager, value);

            ColorManager(level, textColor, textBackgroundColor, () =>
            {
                // Text exactly as wide as the buffer leaves the cursor one line lower than counted, and the input must not move for it.
                var correction = 0;
                var topBeforeWrite = CursorTop;
                try
                {
                    WriteLineEx(value, level);
                    correction = CursorTop - topBeforeWrite - linesToInsert;
                }
                finally
                {
                    RestoreCursor(cursorLocation.Left, cursorLineOffset - correction);
                    OnLinesInsertedEvent(linesToInsert);
                }
            });

            return endOfText;
        }

        private void UpdateTaggedLine(string tag, Location location, string value, OutputLevel level, ConsoleColor? textColor, ConsoleColor? textBackgroundColor)
        {
            var addedLines = location.Move(ConsoleManager, value).Top - location.Top;
            if (addedLines > 0)
            {
                var scrolled = InsertLinesAfter(location.Top, addedLines);
                location = new Location(location.Left, location.Top - scrolled);
                if (location.Top < 0)
                {
                    _tagLocalLocation[tag] = WriteAboveInput(value, level, textColor, textBackgroundColor);
                    return;
                }
            }

            var cursor = new Location(CursorLeft, CursorTop);
            SetCursorPosition(location.Left, location.Top);
            ColorManager(level, textColor, textBackgroundColor, () => WriteRaw(value, false));
            _tagLocalLocation[tag] = new Location(CursorLeft, CursorTop);
            SetCursorPosition(cursor.Left, cursor.Top);
        }

        // Makes room for a tagged line that grows: everything below it, the input included, moves down. Returns how far the screen scrolled to make the room.
        private int InsertLinesAfter(int top, int lineCount)
        {
            var cursorLeft = CursorLeft;
            var cursorTop = CursorTop;
            var bottom = cursorTop - InputLayout.CursorLineOffset + InputLayout.CurrentBufferLineCount - 1;

            var scrolled = Math.Max(0, bottom + lineCount - (BufferHeight - 1));
            if (scrolled > 0)
            {
                SetCursorPosition(BufferWidth - 1, BufferHeight - 1);
                for (var i = 0; i < scrolled; i++)
                    ConsoleManager?.WriteLine(null);
                ShiftTaggedLines(scrolled);
                top -= scrolled;
                bottom -= scrolled;
                cursorTop -= scrolled;
            }

            if (bottom > top)
                MoveBufferArea(0, top + 1, BufferWidth, bottom - top, 0, top + 1 + lineCount);

            _tagLocalLocation = _tagLocalLocation.ToDictionary(x => x.Key, x => x.Value.Top > top ? new Location(x.Value.Left, x.Value.Top + lineCount) : x.Value);
            SetCursorPosition(cursorLeft, cursorTop + lineCount);
            OnLinesInsertedEvent(lineCount);
            return scrolled;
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

        internal void OnInputStateChanged(InputState state)
        {
            InputStateChanged?.Invoke(this, state);
        }

        // Every character any console writes goes through here.
        private void WriteRaw(string value, bool lineFeed)
        {
            if (ConsoleManager == null) return;

            if (ConsoleManager.ForegroundColor == ConsoleManager.BackgroundColor)
            {
                ConsoleManager.ForegroundColor = ConsoleManager.ForegroundColor != ConsoleColor.Black ? ConsoleColor.Black : ConsoleColor.White;
            }

            if (lineFeed)
                ConsoleManager.WriteLine(value);
            else
                ConsoleManager.Write(value);
        }

        protected internal virtual Location WriteLineEx(string value, OutputLevel level)
        {
            var endOfTextLocation = new Location(CursorLeft, CursorTop);
            foreach (var line in value.Split('\n'))
            {
                // A line exactly as wide as the buffer already moves the cursor to the next line, so it takes no line feed of its own.
                var fillsWholeLines = line.Length % BufferWidth == 0 && !string.IsNullOrEmpty(line);
                WriteRaw(line, !fillsWholeLines);
                if (fillsWholeLines) endOfTextLocation = new Location(CursorLeft, CursorTop);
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

        /// <summary>
        /// Writes output. The input's own echo is written at the cursor. Everything else is laid out above the input, which moves down to make room:
        /// with a line feed as a line of its own, and without one as the start of a line that the next output without a line feed continues.
        /// A tag names a line that output with the same tag and no line feed updates in place, wherever it is on the screen by then.
        /// </summary>
        public virtual void Output(IOutput output)
        {
            if (output == null) throw new ArgumentNullException(nameof(output), "No output parameter provided.");

            var echo = output is InputEcho;
            if (!echo && (_mutedTypes?.Contains(output.OutputLevel) ?? false)) return;

            var message = output.TrunkateSingleLine ? (output.Message?.Truncate(BufferWidth) ?? string.Empty) : output.Message;

            lock (CommandEngine.SyncRoot)
            {
                if (echo)
                {
                    WriteAtCursor(message, output.LineFeed, output.OutputLevel, output.TextColor, output.TextBackgroundColor);
                    return;
                }

                message = message ?? string.Empty;
                var tag = string.IsNullOrEmpty(output.Tag) ? (output.LineFeed ? null : OpenLineTag) : output.Tag;
                if (tag == null) _tagLocalLocation.Remove(OpenLineTag);

                if (!output.LineFeed && _tagLocalLocation.TryGetValue(tag, out var location))
                {
                    UpdateTaggedLine(tag, location, message, output.OutputLevel, output.TextColor, output.TextBackgroundColor);
                    return;
                }

                var endOfText = WriteAboveInput(message, output.OutputLevel, output.TextColor, output.TextBackgroundColor);
                if (tag != null) _tagLocalLocation[tag] = endOfText;
            }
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