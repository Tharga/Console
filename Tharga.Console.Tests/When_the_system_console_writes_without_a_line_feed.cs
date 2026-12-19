using System;
using System.IO;
using System.Linq;
using AwesomeAssertions;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Xunit;

namespace Tharga.Console.Tests
{
    [Collection(ProcessStateCollection.Name)]
    public class When_the_system_console_writes_without_a_line_feed
    {
        [Fact]
        public void Should_push_output_written_in_between_down_instead_of_overwriting_it()
        {
            //Arrange: the sample's 'output write' command, writing dots from a background task while other output arrives.
            var consoleManager = new FakeConsoleManager(bufferWidth: 20);
            var console = new TestConsole(consoleManager);

            //Act
            var screen = Intercepted(console, () =>
            {
                System.Console.Write(new string('.', 10));
                console.Output(new WriteEventArgs("Line below"));
                System.Console.Write(new string('.', 12));
            }, consoleManager);

            //Assert
            screen[0].Should().Be(new string('.', 20));
            screen[1].Should().Be("..");
            screen[2].Should().Be("Line below");
        }

        [Fact]
        public void Should_end_the_line_that_a_write_started_with_the_next_write_line()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager();
            var console = new TestConsole(consoleManager);

            //Act
            var screen = Intercepted(console, () =>
            {
                System.Console.Write("a");
                System.Console.WriteLine("b");
                System.Console.Write("c");
            }, consoleManager);

            //Assert
            screen.Where(x => x != null).Should().Equal("ab", "c");
        }

        [Fact]
        public void Should_start_a_new_line_with_a_write_after_a_write_line()
        {
            //Arrange
            var consoleManager = new FakeConsoleManager();
            var console = new TestConsole(consoleManager);

            //Act
            var screen = Intercepted(console, () =>
            {
                System.Console.WriteLine("abc");
                System.Console.Write(".");
                System.Console.Write(".");
            }, consoleManager);

            //Assert
            screen.Where(x => x != null).Should().Equal("abc", "..");
        }

        private static string[] Intercepted(TestConsole console, Action act, FakeConsoleManager consoleManager)
        {
            var originalOut = System.Console.Out;
            var originalError = System.Console.Error;
            var originalIn = System.Console.In;
            try
            {
                new ConsoleManager(TextWriter.Null).Intercept(console);
                act();
                return (string[])consoleManager.LineOutput.Clone();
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
