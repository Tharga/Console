using System;
using System.IO;
using System.Linq;
using System.Threading;
using AwesomeAssertions;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Xunit;

namespace Tharga.Console.Tests
{
    // See #58. Text written without a line feed leaves its line open, and the next text of the same kind continues there.
    [Collection(ProcessStateCollection.Name)]
    public class When_writing_without_a_line_feed
    {
        private const string Prompt = Constants.Prompt;
        private readonly ScriptedKeyInputEngine _keys = new ScriptedKeyInputEngine();
        private readonly FakeConsoleManager _manager;
        private readonly TestConsole _console;
        private string[] _screen;
        private (int Left, int Top) _cursor;

        public When_writing_without_a_line_feed()
        {
            _manager = new FakeConsoleManager(_keys);
            _console = new TestConsole(_manager);
        }

        private int Width => _manager.BufferWidth;
        private int Last => _manager.BufferHeight - 1;

        [Fact]
        public void Should_write_on_its_own_line_above_the_prompt_and_continue_there()
        {
            //Act
            var entry = Enter("ab", () =>
            {
                Partial(".");
                Partial(".");
                Partial(".");
            }, "c");

            //Assert
            _screen.Take(3).Should().Equal("...", Prompt + "ab", null);
            _cursor.Should().Be((Prompt.Length + 2, 1));
            entry.Should().Be("abc");
        }

        [Fact]
        public void Should_complete_the_open_line_above_the_prompt_with_the_next_line()
        {
            //Act
            Enter("ab", () =>
            {
                Partial("Loading ");
                Line("done");
                Partial("Next");
            });

            //Assert
            _screen.Take(4).Should().Equal("Loading done", "Next", Prompt + "ab", null);
        }

        [Fact]
        public void Should_keep_the_rest_of_a_message_with_several_lines_above_the_prompt()
        {
            //Act
            Enter("ab", () =>
            {
                Partial("a\nb");
                Partial("c");
                Line("d\ne");
            });

            //Assert
            _screen.Take(5).Should().Equal("a", "bcd", "e", Prompt + "ab", null);
        }

        [Fact]
        public void Should_write_an_empty_line_above_the_prompt_for_a_line_without_a_message()
        {
            //Act
            var entry = Enter("ab", () => _console.Output(new WriteEventArgs(null)), "c");

            //Assert
            _screen[0].Should().BeNullOrEmpty();
            _screen[1].Should().Be(Prompt + "ab");
            _cursor.Should().Be((Prompt.Length + 2, 1));
            entry.Should().Be("abc");
        }

        [Fact]
        public void Should_complete_the_open_line_when_there_is_no_prompt()
        {
            //Act
            Partial("Loading ");
            Line("done");
            Line("next");

            //Assert
            _manager.LineOutput.Take(3).Should().Equal("Loading done", "next", null);
            (_manager.CursorLeft, _manager.CursorTop).Should().Be((0, 2));
        }

        [Fact]
        public void Should_not_overwrite_the_open_line_with_a_tagged_line()
        {
            //Act
            Partial("Loading ");
            Line("status", "t");

            //Assert
            _manager.LineOutput.Take(3).Should().Equal("Loading ", "status", null);
        }

        [Fact]
        public void Should_start_a_prompt_on_the_open_line()
        {
            //Arrange
            Partial("Name ");

            //Act
            Enter("ab", () => Partial("."));

            //Assert
            _screen.Take(3).Should().Equal(".", "Name " + Prompt + "ab", null);
        }

        [Fact]
        public void Should_not_continue_a_line_from_before_the_entry_was_finished()
        {
            //Arrange
            Enter("ab", () => Partial("..."));

            //Act
            Partial("Running");

            //Assert
            _manager.LineOutput.Take(4).Should().Equal("...", Prompt + "ab", "Running", null);
        }

        [Fact]
        public void Should_push_the_lines_below_a_tagged_line_down_when_it_wraps()
        {
            //Arrange
            Line(new string('x', Width - 2), "t");
            Line("After 1");
            Line("other", "o");
            Line("After 2");

            //Act
            Partial("12345", "t");
            Partial("!", "o");

            //Assert
            _manager.LineOutput.Take(6).Should().Equal(new string('x', Width - 2) + "12", "345", "After 1", "other!", "After 2", null);
            _manager.CursorTop.Should().Be(5);
        }

        [Fact]
        public void Should_push_the_lines_and_the_prompt_down_when_a_tagged_line_wraps()
        {
            //Act
            var entry = Enter("ab", () =>
            {
                Line(new string('x', Width - 2), "t");
                Line("After 1");
                Partial("12345", "t");
            }, "c");

            //Assert
            _screen.Take(5).Should().Equal(new string('x', Width - 2) + "12", "345", "After 1", Prompt + "ab", null);
            _cursor.Should().Be((Prompt.Length + 2, 3));
            entry.Should().Be("abc");
        }

        [Fact]
        public void Should_continue_a_tagged_line_that_fills_the_width_on_a_new_line_above_the_prompt()
        {
            //Act
            Enter("ab", () =>
            {
                Partial(new string('x', Width), "t");
                Partial("1", "t");
                Partial("2", "t");
            });

            //Assert
            _screen.Take(4).Should().Equal(new string('x', Width), "12", Prompt + "ab", null);
        }

        [Fact]
        public void Should_continue_a_line_that_was_started_on_the_last_line_of_the_buffer()
        {
            //Arrange
            for (var i = 0; i < Last; i++) Line($"Line {i}");

            //Act
            Enter("ab", () =>
            {
                Partial(".");
                Partial(".");
                Partial("a", "t");
                Partial("b", "t");
            });

            //Assert
            _screen.Skip(Last - 3).Should().Equal($"Line {Last - 1}", "..", "ab", Prompt + "ab");
        }

        [Fact]
        public void Should_wrap_on_the_last_lines_of_the_buffer()
        {
            //Arrange
            for (var i = 0; i < Last; i++) Line($"Line {i}");

            //Act
            Enter("ab", () =>
            {
                Partial(new string('x', Width - 1), "t");
                Line("After");
                Partial("123", "t");
            });

            //Assert
            _screen.Skip(Last - 4).Should().Equal($"Line {Last - 1}", new string('x', Width - 1) + "1", "23", "After", Prompt + "ab");
        }

        [Fact]
        public void Should_write_a_new_line_when_wrapping_scrolls_the_tagged_line_out_of_the_buffer()
        {
            //Arrange
            Line(new string('x', Width - 1), "t");
            for (var i = 0; i < Last - 1; i++) Line($"Line {i}");

            //Act
            Partial("123", "t");

            //Assert
            _manager.LineOutput.Count(x => x == "123").Should().Be(1);
            _manager.LineOutput.Should().Contain($"Line {Last - 2}");
        }

        [Fact]
        public void Should_lay_out_dots_from_the_system_console_above_the_prompt()
        {
            //Arrange: what the write command in the sample does, with other output in between.
            string entry = null;

            //Act
            Intercepted(() => entry = Enter("ab", () =>
            {
                for (var i = 0; i < Width + 10; i++)
                {
                    System.Console.Write(".");
                    if (i == 20) Line("Other output");
                }
            }, "c"));

            //Assert
            _screen.Take(5).Should().Equal(new string('.', Width), new string('.', 10), "Other output", Prompt + "ab", null);
            _cursor.Should().Be((Prompt.Length + 2, 3));
            entry.Should().Be("abc");
        }

        [Fact]
        public void Should_continue_where_the_system_console_wrote_last()
        {
            //Act
            Intercepted(() =>
            {
                System.Console.Write("a");
                System.Console.WriteLine("b");
                System.Console.Write("c");
                System.Console.Write("d");
                System.Console.WriteLine();
                System.Console.WriteLine("e");
            });

            //Assert
            _manager.LineOutput.Take(4).Should().Equal("ab", "cd", "e", null);
        }

        private void Line(string message, string tag = null)
        {
            _console.Output(new WriteEventArgs(message, tag: tag));
        }

        private void Partial(string message, string tag = null)
        {
            _console.Output(new WriteEventArgs(message, lineFeed: false, tag: tag));
        }

        // Types the text, runs the output while the prompt is open, remembers the screen, and finishes the entry.
        private string Enter(string text, Action output, string more = "")
        {
            _keys.Keys(text)
                .Then(output)
                .Then(() =>
                {
                    _screen = (string[])_manager.LineOutput.Clone();
                    _cursor = (_manager.CursorLeft, _manager.CursorTop);
                })
                .Keys(more + "\r");

            return new InputInstance(_console, Prompt, null, CancellationToken.None).ReadLine<string>(null, true);
        }

        private void Intercepted(Action action)
        {
            var originalOut = System.Console.Out;
            var originalError = System.Console.Error;
            var originalIn = System.Console.In;
            try
            {
                new ConsoleManager(TextWriter.Null).Intercept(_console);
                action();
            }
            finally
            {
                System.Console.SetOut(originalOut);
                System.Console.SetError(originalError);
                System.Console.SetIn(originalIn);
            }
        }
    }
}
