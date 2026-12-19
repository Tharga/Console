using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading;
using Tharga.Console.Consoles.Base;
using Tharga.Console.Entities;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Helpers
{
    internal class InputInstance : IDisposable
    {
        private readonly object _locationLock = new object();
        private bool _finished;
        private readonly string _paramName;
        private readonly char? _passwordChar;

        private readonly IConsole _console;
        private readonly InputLayout _layout;
        private static readonly Dictionary<string, List<string>> _commandHistory = new Dictionary<string, List<string>>();
        private int _commandHistoryIndex = -1;
        private Location _startLocation;
        private object _selection;

        private InputBuffer _inputBuffer;
        private readonly CancellationToken _cancellationToken;


        public InputInstance(IConsole console, string paramName, char? passwordChar, CancellationToken cancellationToken)
        {
            if (console == null) throw new ArgumentNullException(nameof(console), "No console provided.");

            _console = console;
            _layout = (console as ConsoleBase)?.InputLayout ?? new InputLayout();
            _paramName = paramName;
            _passwordChar = passwordChar;
            _cancellationToken = cancellationToken;

            // Set the start location before subscribing. The handlers read it, and output written on another thread
            // can raise the events as soon as they are subscribed. See #60.
            _startLocation = new Location(CursorLeft, CursorTop);
            _console.PushBufferDownEvent += PushBufferDownEvent;
            _console.LinesInsertedEvent += LinesInsertedEvent;
        }

        private int CursorLeft => _console.CursorLeft;
        private int CursorTop => _console.CursorTop;
        private int BufferWidth => _console.BufferWidth;
        private int BufferHeight => _console.BufferHeight;

        private void SetCursorPosition(int left, int top)
        {
            _console.SetCursorPosition(left, top);
        }

        // Makes the requested number of free lines after the input buffer and puts the cursor back where it was.
        private void PushBufferDownEvent(object sender, PushBufferDownEventArgs e)
        {
            lock (CommandEngine.SyncRoot)
            {
                var location = new Location(CursorLeft, CursorTop);
                if (_inputBuffer != null) MoveCursorToEnd(_startLocation, _inputBuffer);

                var topWithoutScroll = CursorTop + e.LineCount;
                for (var i = 0; i < e.LineCount; i++)
                    _console.Output(new InputEcho(null, true));

                // Line feeds on the last line scroll the screen, which moves the input buffer up.
                var scrolled = Math.Max(0, topWithoutScroll - CursorTop);
                lock (_locationLock)
                {
                    _startLocation = new Location(_startLocation.Left, Math.Max(0, _startLocation.Top - scrolled));
                }

                SetCursorPosition(location.Left, Math.Max(0, location.Top - scrolled));
            }
        }

        private void LinesInsertedEvent(object sender, LinesInsertedEventArgs e)
        {
            lock (_locationLock)
            {
                var top = _startLocation.Top + e.LineCount;
                var lastTop = BufferHeight - InputLineCount;
                if (top > lastTop) top = lastTop;
                _startLocation = new Location(_startLocation.Left, top);
            }
        }

        // The number of lines the input buffer takes up on the screen, from its start location.
        private int InputLineCount => BufferWidth > 0 ? (_startLocation.Left + (_inputBuffer?.Length ?? 0)) / BufferWidth + 1 : 1;

        public T ReadLine<T>(CommandTreeNode<T> selection, bool allowEscape)
        {
            var console = _console as ConsoleBase;
            console?.OnInputStateChanged(GetInputState(selection));
            try
            {
                return ReadEntry(selection, allowEscape);
            }
            finally
            {
                console?.OnInputStateChanged(InputState.None);
            }
        }

        internal InputState GetInputState<T>(CommandTreeNode<T> selection)
        {
            if (_paramName == Constants.Prompt) return new InputState(InputKind.Prompt, null);

            var options = selection?.Subs.Select(x => x.Value).Where(x => !string.IsNullOrWhiteSpace(x)).ToArray();
            return _passwordChar == null && options?.Length > 0
                ? new InputState(InputKind.Options, options)
                : new InputState(InputKind.Free, null);
        }

        private T ReadEntry<T>(CommandTreeNode<T> selection, bool allowEscape)
        {
            _inputBuffer = new InputBuffer();
            _inputBuffer.InputBufferChangedEvent += InputBufferChangedEvent;

            _console.Output(new InputEcho($"{_paramName}{(_paramName != Constants.Prompt ? ": " : string.Empty)}"));
            lock (_locationLock)
            {
                _startLocation = new Location(CursorLeft, CursorTop);
            }

            while (true)
            {
                try
                {
                    var preEntryBuffWidth = BufferWidth;
                    var preEntryCursorLocationTop = CursorTop;
                    var preStartCursorLocationTop = _startLocation.Top;

                    var readKey = _console.ReadKey(_cancellationToken);
                    lock (CommandEngine.SyncRoot)
                    {
                        var currentScreenLocation = new Location(CursorLeft, CursorTop); //This is where the cursor actually is on screen.

                        //This code handle buffer resize on a running console.
                        if (preEntryBuffWidth != BufferWidth)
                        {
                            if (currentScreenLocation.Top != preEntryCursorLocationTop || _startLocation.Top != preStartCursorLocationTop)
                            {
                                lock (_locationLock)
                                {
                                    var pop1 = currentScreenLocation.Top - preEntryCursorLocationTop;
                                    var pop2 = preStartCursorLocationTop - _startLocation.Top;
                                    var top = _startLocation.Top + pop1 + pop2;
                                    if (top >= BufferHeight) top = BufferHeight - 1;
                                    _startLocation = new Location(_startLocation.Left, top);
                                }
                            }
                        }

                        var currentBufferPosition = ((currentScreenLocation.Top - _startLocation.Top) * BufferWidth) + currentScreenLocation.Left - _startLocation.Left;
                        //Debug.WriteLine($"cbp: {currentBufferPosition} = (({currentScreenLocation.Top} - {_startLocation.Top}) * {_console.BufferWidth}) + {currentScreenLocation.Left} - {_startLocation.Left}");
                        //System.Console.Title = $"cbp: {currentBufferPosition} = (({currentScreenLocation.Top} - {_startLocation.Top}) * {_console.BufferWidth}) + {currentScreenLocation.Left} - {_startLocation.Left}";
                        if (currentBufferPosition < 0)
                        {
                            // The start anchor is stale (window resize, scroll, or external output moved the cursor above it).
                            // Re-anchor to the current cursor instead of throwing on every subsequent keystroke.
                            Debug.WriteLine($"InputInstance: recovering from negative buffer position (start={_startLocation.Top}, screen={currentScreenLocation.Top}). Re-anchoring.");
                            var recovered = RecoverNegativeBufferPosition(currentBufferPosition, currentScreenLocation, _startLocation);
                            lock (_locationLock)
                            {
                                _startLocation = recovered.StartLocation;
                            }
                            currentBufferPosition = recovered.BufferPosition;
                        }

                        if (IsOutputKey(readKey))
                        {
                            var input = readKey.KeyChar;
                            currentScreenLocation = ScrollEntryAboveLastLine(currentScreenLocation);
                            InsertText(currentScreenLocation, input, _inputBuffer, currentBufferPosition, _startLocation);
                        }
                        else if (readKey.Modifiers == ConsoleModifiers.Control)
                        {
                            switch (readKey.Key)
                            {
                                //case ConsoleKey.V:
                                //    var input = System.Windows.Clipboard.GetText().ToArray();
                                //    foreach (var chr in input)
                                //    {
                                //        InsertText(currentScreenLocation, chr, _inputBuffer, currentBufferPosition, _startLocation);
                                //        if (currentScreenLocation.Left == BufferWidth - 1)
                                //            currentScreenLocation = new Location(0, currentScreenLocation.Top + 1);
                                //        else
                                //            currentScreenLocation = new Location(currentScreenLocation.Left + 1, currentScreenLocation.Top);
                                //        currentBufferPosition++;
                                //    }

                                //    break;

                                case ConsoleKey.LeftArrow:
                                    if (currentBufferPosition > 0)
                                    {
                                        var leftOfCursor = _inputBuffer.ToString().Substring(0, currentBufferPosition).TrimEnd(' ');
                                        var last = leftOfCursor.LastIndexOf(' ');
                                        if (last != -1)
                                            SetCursorPosition(last + _startLocation.Left + 1, CursorTop);
                                        else
                                            SetCursorPosition(_startLocation.Left, CursorTop);
                                    }

                                    break;

                                case ConsoleKey.RightArrow:
                                    var l2 = _inputBuffer.ToString().IndexOf(' ', currentBufferPosition);
                                    if (l2 != -1)
                                    {
                                        while (_inputBuffer.ToString().Length > l2 + 1 && _inputBuffer.ToString()[l2 + 1] == ' ')
                                            l2++;
                                        SetCursorPosition(l2 + _startLocation.Left + 1, CursorTop);
                                    }
                                    else
                                    {
                                        SetCursorPosition(_inputBuffer.ToString().Length + _startLocation.Left, CursorTop);
                                    }

                                    break;

                                default:
                                    Trace.TraceWarning("No action for ctrl-" + readKey.Key);
                                    break;
                            }
                        }
                        else
                        {
                            switch (readKey.Key)
                            {
                                case ConsoleKey.Enter:
                                    return Enter(selection);

                                case ConsoleKey.LeftArrow:
                                    if (currentBufferPosition == 0) continue;
                                    MoveCursorLeft();
                                    break;

                                case ConsoleKey.RightArrow:
                                    if (currentBufferPosition == _inputBuffer.Length) continue;
                                    MoveCursorRight();
                                    break;

                                case ConsoleKey.Home:
                                    MoveCursorToStart(_startLocation);
                                    break;

                                case ConsoleKey.End:
                                    MoveCursorToEnd(_startLocation, _inputBuffer);
                                    break;

                                case ConsoleKey.DownArrow:
                                case ConsoleKey.UpArrow:
                                    RecallCommandHistory(readKey, _inputBuffer);
                                    break;

                                case ConsoleKey.Delete:
                                    if (currentBufferPosition == _inputBuffer.Length) continue;
                                    MoveBufferLeft(new Location(currentScreenLocation.Left + 1, currentScreenLocation.Top), _inputBuffer, _startLocation);
                                    _inputBuffer.RemoveAt(currentBufferPosition);
                                    _layout.CurrentBufferLineCount = (int)Math.Ceiling((decimal)(_inputBuffer.Length - BufferWidth + _startLocation.Left + 1) / BufferWidth);
                                    break;

                                case ConsoleKey.Backspace:
                                    if (currentBufferPosition == 0) continue;
                                    MoveBufferLeft(currentScreenLocation, _inputBuffer, _startLocation);
                                    _inputBuffer.RemoveAt(currentBufferPosition - 1);
                                    MoveCursorLeft();
                                    _layout.CurrentBufferLineCount = (int)Math.Ceiling((decimal)(_inputBuffer.Length - BufferWidth + _startLocation.Left + 1) / BufferWidth);
                                    break;

                                case ConsoleKey.Escape:
                                    if (allowEscape)
                                    {
                                        if (_inputBuffer.IsEmpty)
                                        {
                                            _console.Output(new InputEcho(null, true));
                                            throw new CommandEscapeException();
                                        }
                                    }
                                    else
                                    {
                                    }

                                    Clear(_inputBuffer);
                                    break;

                                case ConsoleKey.Tab:
                                    if (selection != null)
                                    {
                                        CommandTreeNode<T> s;
                                        if (_selection == null)
                                        {
                                            if (readKey.Modifiers == ConsoleModifiers.Shift)
                                                s = selection.SelectLast(_inputBuffer.ToString());
                                            else
                                                s = selection.Select(_inputBuffer.ToString());
                                        }
                                        else
                                        {
                                            if (readKey.Modifiers == ConsoleModifiers.Shift)
                                                s = selection.Previous(_selection as CommandTreeNode<T>);
                                            else
                                                s = selection.Next(_selection as CommandTreeNode<T>);
                                        }

                                        if (s != null)
                                        {
                                            Clear(_inputBuffer);
                                            _console.Output(new InputEcho(s.FullValuePath));
                                            _inputBuffer.Add(s.FullValuePath);
                                            _layout.CurrentBufferLineCount = (int)Math.Ceiling((decimal)(_inputBuffer.Length - BufferWidth + _startLocation.Left + 1) / BufferWidth);
                                            _selection = s;
                                        }
                                    }

                                    break;

                                case ConsoleKey.PageUp:
                                case ConsoleKey.PageDown:
                                case ConsoleKey.LeftWindows:
                                case ConsoleKey.RightWindows:
                                case ConsoleKey.Applications:
                                case ConsoleKey.Insert:
                                case ConsoleKey.F1:
                                case ConsoleKey.F2:
                                case ConsoleKey.F3:
                                case ConsoleKey.F4:
                                case ConsoleKey.F5:
                                case ConsoleKey.F6:
                                case ConsoleKey.F7:
                                case ConsoleKey.F8:
                                case ConsoleKey.F9:
                                case ConsoleKey.F10:
                                case ConsoleKey.F11:
                                case ConsoleKey.F12:
                                case ConsoleKey.F13:
                                case ConsoleKey.Oem1:
                                    //Ignore
                                    break;

                                default:
                                    throw new ArgumentOutOfRangeException($"Key {readKey.Key} is not handled ({readKey.KeyChar}).");
                            }
                        }

                        _layout.CursorLineOffset = CursorTop - _startLocation.Top;
                    }
                }
                catch (OperationCanceledException exception)
                {
                    Trace.TraceWarning(exception.Message);
                    //NOTE: Operation was cancelled, causing what ever is in the buffer to be returned, or, should an empty selection be returned?
                    return Enter(selection);
                }
                catch (CommandEscapeException)
                {
                    throw;
                }
                catch (KeyInputException)
                {
                    throw;
                }
                catch (Exception exception)
                {
                    Trace.TraceError(exception.Message);
                    _console.OutputError(exception);
                }
            }
        }

        // An echo that fills the last cell of the screen buffer scrolls the screen, so make the room first and move the entry up with it. See #79.
        private Location ScrollEntryAboveLastLine(Location currentScreenLocation)
        {
            if (BufferWidth <= 1) return currentScreenLocation;

            var endTop = _startLocation.Top + ((_startLocation.Left + _inputBuffer.Length + 1) / BufferWidth);
            var lines = endTop - BufferHeight + 1;
            if (lines <= 0) return currentScreenLocation;

            MoveCursorToEnd(_startLocation, _inputBuffer);
            for (var i = 0; i < lines; i++)
                _console.Output(new InputEcho(null, true));

            lock (_locationLock)
            {
                _startLocation = new Location(_startLocation.Left, Math.Max(0, _startLocation.Top - lines));
            }

            var scrolledLocation = new Location(currentScreenLocation.Left, Math.Max(0, currentScreenLocation.Top - lines));
            SetCursorPosition(scrolledLocation.Left, scrolledLocation.Top);
            return scrolledLocation;
        }

        private T Enter<T>(CommandTreeNode<T> selection)
        {
            var response = GetResponse(selection, _inputBuffer);
            RememberCommandHistory(_inputBuffer);
            return response;
        }

        private bool IsOutputKey(ConsoleKeyInfo readKey)
        {
            if (readKey.Modifiers == ConsoleModifiers.Control)
                return false;

            switch (readKey.Key)
            {
                case ConsoleKey.Enter:
                case ConsoleKey.LeftArrow:
                case ConsoleKey.RightArrow:
                case ConsoleKey.Home:
                case ConsoleKey.End:
                case ConsoleKey.DownArrow:
                case ConsoleKey.UpArrow:
                case ConsoleKey.Delete:
                case ConsoleKey.Backspace:
                case ConsoleKey.Escape:
                case ConsoleKey.Tab:
                case ConsoleKey.PageUp:
                case ConsoleKey.PageDown:
                case ConsoleKey.LeftWindows:
                case ConsoleKey.RightWindows:
                case ConsoleKey.Applications:
                case ConsoleKey.Insert:
                case ConsoleKey.F1:
                case ConsoleKey.F2:
                case ConsoleKey.F3:
                case ConsoleKey.F4:
                case ConsoleKey.F5:
                case ConsoleKey.F6:
                case ConsoleKey.F7:
                case ConsoleKey.F8:
                case ConsoleKey.F9:
                case ConsoleKey.F10:
                case ConsoleKey.F11:
                case ConsoleKey.F12:
                case ConsoleKey.F13:
                    return false;
                case ConsoleKey.Oem1: //This is the : key on an english keyboard
                    return true;
                default:
                    return true;
            }
        }

        private void RecallCommandHistory(ConsoleKeyInfo readKey, InputBuffer inputBuffer)
        {
            if (_commandHistory.ContainsKey(_paramName) && _passwordChar == null)
            {
                var chi = GetNextCommandHistoryIndex(readKey, _commandHistoryIndex);

                Clear(inputBuffer);
                _commandHistoryIndex = chi;
                _console.Output(new InputEcho(_commandHistory[_paramName][_commandHistoryIndex]));
                inputBuffer.Add(_commandHistory[_paramName][_commandHistoryIndex]);
            }
        }

        private int GetNextCommandHistoryIndex(ConsoleKeyInfo readKey, int commandHistoryIndex)
        {
            if (commandHistoryIndex == -1)
            {
                if (readKey.Key == ConsoleKey.UpArrow)
                {
                    commandHistoryIndex = _commandHistory[_paramName].Count - 1;
                }
                else
                {
                    commandHistoryIndex = 0;
                }
            }
            else if (readKey.Key == ConsoleKey.UpArrow)
            {
                commandHistoryIndex++;
                if (commandHistoryIndex == _commandHistory[_paramName].Count)
                {
                    commandHistoryIndex = 0;
                }
            }
            else if (readKey.Key == ConsoleKey.DownArrow)
            {
                commandHistoryIndex--;
                if (commandHistoryIndex < 0)
                {
                    commandHistoryIndex = _commandHistory[_paramName].Count - 1;
                }
            }

            return commandHistoryIndex;
        }

        private void RememberCommandHistory(InputBuffer inputBuffer)
        {
            if (inputBuffer.Length == 0)
            {
                return;
            }

            if (!_commandHistory.ContainsKey(_paramName))
            {
                _commandHistory.Add(_paramName, new List<string>());
            }

            var inputString = inputBuffer.ToString();

            _commandHistory[_paramName].RemoveAll(x => string.Compare(inputString, x, StringComparison.InvariantCulture) == 0);
            _commandHistory[_paramName].Add(inputString);
        }

        private void Clear(InputBuffer inputBuffer)
        {
            _commandHistoryIndex = -1;
            MoveCursorToStart(_startLocation);
            _console.Output(new InputEcho(new string(' ', inputBuffer.Length)));
            MoveCursorToStart(_startLocation);
            inputBuffer.Clear();
            _layout.CurrentBufferLineCount = (int)Math.Ceiling((decimal)(inputBuffer.Length - BufferWidth + _startLocation.Left + 1) / BufferWidth);
        }

        private T GetResponse<T>(CommandTreeNode<T> selection, InputBuffer inputBuffer)
        {
            if (_finished) throw new InvalidOperationException("Cannot get response more than once from a single input manager.");

            T response;
            if (selection != null)
            {
                if (_selection != null)
                {
                    FinishEntryLine();
                    var v = _selection as CommandTreeNode<T>;
                    response = v == null ? default(T) : v.Key;
                }
                else
                {
                    var items = selection.Subs.Where(x => string.Equals(x.Value, inputBuffer.ToString(), StringComparison.CurrentCultureIgnoreCase)).ToArray();
                    if (!items.Any())
                    {
                        try
                        {
                            response = (T)TypeDescriptor.GetConverter(typeof(T)).ConvertFromInvariantString(inputBuffer.ToString());
                            FinishEntryLine();
                        }
                        catch (FormatException exception)
                        {
                            throw new EntryException("No item match the entry.", exception);
                        }
                        catch (Exception exception)
                        {
                            throw new EntryException("No item match the entry.", exception);
                        }
                    }
                    else
                    {
                        if (items.Count() > 1)
                        {
                            throw new EntryException("There are several matches to the entry.");
                        }

                        FinishEntryLine();
                        response = items.Single().Key;
                    }
                }
            }
            else
            {
                response = (T)TypeDescriptor.GetConverter(typeof(T)).ConvertFromInvariantString(inputBuffer.ToString());
                FinishEntryLine();
            }

            _finished = true;
            return response;
        }

        // The line feed of a finished entry goes after the whole entry, wherever the cursor is, and the entry no longer counts as an input buffer. See #62.
        private void FinishEntryLine()
        {
            MoveCursorToEnd(_startLocation, _inputBuffer);
            _console.Output(new InputEcho(null, true));
            _layout.CurrentBufferLineCount = 0;
            _layout.CursorLineOffset = 0;
        }

        private void InputBufferChangedEvent(object sender, InputBufferChangedEventArgs e)
        {
            _selection = null;
        }

        private void InsertText(Location currentScreenLocation, char input, InputBuffer inputBuffer, int currentBufferPosition, Location startLocation)
        {
            if (BufferWidth <= 1) throw new ArgumentException("BufferWidth needs to be larger than 1.");

            //Check if the text to the right is on more than one line
            var charsToTheRight = inputBuffer.Length - currentBufferPosition;
            var bufferToTheRight = BufferWidth - currentScreenLocation.Left - startLocation.Left + 1;
            if (charsToTheRight > bufferToTheRight)
            {
                var lines = (int)Math.Ceiling((decimal)(inputBuffer.Length - BufferWidth + startLocation.Left + 1) / BufferWidth);
                for (var i = lines; i > 0; i--)
                {
                    _console.MoveBufferArea(0, currentScreenLocation.Top + i - 1 + 1, BufferWidth - 1, 1, 1, currentScreenLocation.Top + i - 1 + 1);
                    _console.MoveBufferArea(BufferWidth - 1, currentScreenLocation.Top + i - 1, 1, 1, 0, currentScreenLocation.Top + i - 1 + 1);
                }
            }

            _console.MoveBufferArea(currentScreenLocation.Left, currentScreenLocation.Top, BufferWidth - currentScreenLocation.Left, 1, currentScreenLocation.Left + 1, currentScreenLocation.Top);
            if (input == 9)
            {
                _console.Output(new InputEcho(((char)26).ToString(CultureInfo.InvariantCulture)));
            }
            else
            {
                _console.Output(new InputEcho(_passwordChar?.ToString() ?? input.ToString()));
            }

            inputBuffer.Insert(currentBufferPosition, input.ToString(CultureInfo.InvariantCulture));
            _layout.CurrentBufferLineCount = (int)Math.Ceiling((decimal)(inputBuffer.Length - BufferWidth + _startLocation.Left + 1) / BufferWidth);
        }

        private void MoveBufferLeft(Location currentScreenLocation, InputBuffer inputBuffer, Location startLocation)
        {
            if (currentScreenLocation.Left == 0)
            {
                currentScreenLocation = new Location(BufferWidth, currentScreenLocation.Top - 1);
            }

            var targetLeft = currentScreenLocation.Left - 1;

            _console.MoveBufferArea(currentScreenLocation.Left, currentScreenLocation.Top, BufferWidth - currentScreenLocation.Left, 1, targetLeft, currentScreenLocation.Top);

            var done = BufferWidth - startLocation.Left;
            var line = 1;
            while (inputBuffer.Length >= done)
            {
                _console.MoveBufferArea(0, currentScreenLocation.Top + line, 1, 1, BufferWidth - 1, currentScreenLocation.Top + line - 1);
                _console.MoveBufferArea(1, currentScreenLocation.Top + line, BufferWidth - 1, 1, 0, currentScreenLocation.Top + line);

                done += BufferWidth;
                line++;
            }
        }

        private void MoveCursorToStart(Location startLocation)
        {
            SetCursorPosition(startLocation.Left, startLocation.Top);
        }

        private void MoveCursorToEnd(Location startLocation, InputBuffer inputBuffer)
        {
            var pos = startLocation.Left + inputBuffer.Length;
            var ln = 0;
            while (pos > BufferWidth)
            {
                ln++;
                pos -= BufferWidth;
            }

            if(pos == BufferWidth)
                SetCursorPosition(0, startLocation.Top + ln + 1);
            else
                SetCursorPosition(pos, startLocation.Top + ln);
        }

        private void MoveCursorRight()
        {
            if (CursorLeft == BufferWidth - 1)
            {
                SetCursorPosition(0, CursorTop + 1);
            }
            else
            {
                SetCursorPosition(CursorLeft + 1, CursorTop);
            }
        }

        private void MoveCursorLeft()
        {
            if (CursorLeft == 0)
            {
                SetCursorPosition(BufferWidth - 1, CursorTop - 1);
            }
            else
            {
                SetCursorPosition(CursorLeft - 1, CursorTop);
            }
        }

        public void Cancel()
        {
            throw new NotImplementedException();
        }

        public void Dispose()
        {
            _console.PushBufferDownEvent -= PushBufferDownEvent;
            _console.LinesInsertedEvent -= LinesInsertedEvent;
        }

        internal static (Location StartLocation, int BufferPosition) RecoverNegativeBufferPosition(int currentBufferPosition, Location currentScreenLocation, Location startLocation)
        {
            if (currentBufferPosition >= 0) return (startLocation, currentBufferPosition);
            return (currentScreenLocation, 0);
        }
    }
}