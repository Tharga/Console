using System.Linq;
using System.Threading;
using AwesomeAssertions;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Xunit;

namespace Tharga.Console.Tests
{
    public class When_output_is_written_without_a_line_feed
    {
        [Fact]
        public void Should_push_the_lines_below_a_tagged_line_down_when_its_update_wraps()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager(bufferWidth: 20);
            var console = new TestConsole(consoleManager);
            console.Output(new WriteEventArgs("progress", tag: "t"));
            console.Output(new WriteEventArgs("Line below"));

            //Act
            console.Output(new WriteEventArgs(new string('.', 15), lineFeed: false, tag: "t"));

            //Assert
            consoleManager.LineOutput[0].Should().Be("progress" + new string('.', 12));
            consoleManager.LineOutput[1].Should().Be("...");
            consoleManager.LineOutput[2].Should().Be("Line below");
            consoleManager.CursorTop.Should().Be(3);
        }

        [Fact]
        public void Should_push_the_lines_below_a_tagged_line_down_when_its_update_wraps_on_the_last_line_of_the_buffer()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager(bufferWidth: 20);
            var console = new TestConsole(consoleManager);
            for (var i = 0; i < consoleManager.BufferHeight - 4; i++)
                console.Output(new WriteEventArgs($"Line {i}"));
            console.Output(new WriteEventArgs("progress", tag: "t"));
            console.Output(new WriteEventArgs("After 0"));
            console.Output(new WriteEventArgs("After 1"));
            var last = consoleManager.BufferHeight - 1;

            //Act
            console.Output(new WriteEventArgs(new string('.', 15), lineFeed: false, tag: "t"));

            //Assert
            consoleManager.LineOutput[last - 4].Should().Be("progress" + new string('.', 12));
            consoleManager.LineOutput[last - 3].Should().Be("...");
            consoleManager.LineOutput[last - 2].Should().Be("After 0");
            consoleManager.LineOutput[last - 1].Should().Be("After 1");
            consoleManager.CursorTop.Should().Be(last);
        }

        [Fact]
        public void Should_still_find_a_tagged_line_that_a_wrapping_update_pushed_down()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager(bufferWidth: 20);
            var console = new TestConsole(consoleManager);
            console.Output(new WriteEventArgs("first", tag: "a"));
            console.Output(new WriteEventArgs("second", tag: "b"));
            console.Output(new WriteEventArgs(new string('.', 20), lineFeed: false, tag: "a"));

            //Act
            console.Output(new WriteEventArgs(" done", lineFeed: false, tag: "b"));

            //Assert
            consoleManager.LineOutput[0].Should().Be("first" + new string('.', 15));
            consoleManager.LineOutput[1].Should().Be(new string('.', 5));
            consoleManager.LineOutput[2].Should().Be("second done");
        }

        [Fact]
        public void Should_keep_echoing_the_input_when_default_output_is_muted()
        {
            //Arrange
            var keys = new ScriptedKeyInputEngine();
            var consoleManager = new FakeConsoleManager(keys);
            var console = new TestConsole(consoleManager);
            console.Mute(OutputLevel.Default);
            keys.Keys("ab\r");

            //Act
            var entry = new InputInstance(console, Constants.Prompt, null, CancellationToken.None).ReadLine<string>(null, true);

            //Assert
            entry.Should().Be("ab");
            consoleManager.LineOutput.Should().Contain(Constants.Prompt + "ab");
        }

        [Fact]
        public void Should_continue_on_the_same_line()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager();
            var console = new TestConsole(consoleManager);
            console.Output(new WriteEventArgs("Loading", lineFeed: false));

            //Act
            console.Output(new WriteEventArgs("...", lineFeed: false));

            //Assert
            consoleManager.LineOutput[0].Should().Be("Loading...");
            consoleManager.LineOutput[1].Should().BeNull();
            consoleManager.CursorTop.Should().Be(1);
        }

        [Fact]
        public void Should_start_a_new_line_after_output_with_a_line_feed()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager();
            var console = new TestConsole(consoleManager);
            console.Output(new WriteEventArgs("a", lineFeed: false));
            console.Output(new WriteEventArgs("b"));

            //Act
            console.Output(new WriteEventArgs("c", lineFeed: false));

            //Assert
            consoleManager.LineOutput.Where(x => x != null).Should().Equal("a", "b", "c");
        }

        [Fact]
        public void Should_write_above_the_prompt_and_leave_the_entry_alone()
        {
            //Arrange
            var keys = new ScriptedKeyInputEngine();
            var consoleManager = new FakeConsoleManager(keys);
            var console = new TestConsole(consoleManager);
            string[] screen = null;
            keys.Keys("ab")
                .Then(() => console.Output(new WriteEventArgs("progress", lineFeed: false)))
                .Then(() => console.Output(new WriteEventArgs("...", lineFeed: false)))
                .Then(() => screen = (string[])consoleManager.LineOutput.Clone())
                .Keys("c\r");

            //Act
            var entry = new InputInstance(console, Constants.Prompt, null, CancellationToken.None).ReadLine<string>(null, true);

            //Assert
            screen[0].Should().Be("progress...");
            screen[1].Should().Be(Constants.Prompt + "ab");
            consoleManager.LineOutput[1].Should().Be(Constants.Prompt + "abc");
            entry.Should().Be("abc");
        }
    }
}
