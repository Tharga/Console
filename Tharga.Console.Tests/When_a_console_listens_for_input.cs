using System.Threading;
using AwesomeAssertions;
using Tharga.Console.Commands;
using Tharga.Console.Interfaces;
using Xunit;

namespace Tharga.Console.Tests
{
    public class When_a_console_listens_for_input
    {
        [Fact]
        public void Should_not_start_listening_before_the_engine_starts()
        {
            //Arrange
            var console = new ListeningConsole();
            var root = new RootCommand(console);

            //Act
            _ = new CommandEngine(root);

            //Assert
            console.RootCommand.Should().BeNull();
        }

        [Fact]
        public void Should_start_listening_for_the_commands_of_the_root_command_when_the_engine_starts()
        {
            //Arrange
            var console = new ListeningConsole();
            var root = new RootCommand(console);
            var engine = new CommandEngine(root);

            //Act
            engine.Start(new[] { "exit" });

            //Assert
            console.RootCommand.Should().BeSameAs(root);
        }

        [Fact]
        public void Should_stop_listening_when_the_engine_stops()
        {
            //Arrange
            var console = new ListeningConsole();
            var engine = new CommandEngine(new RootCommand(console));

            //Act
            engine.Start(new[] { "exit" });

            //Assert
            console.StopToken.IsCancellationRequested.Should().BeTrue();
        }

#pragma warning disable CS0618, CS0672
        [Fact]
        public void Should_still_attach_a_console_that_overrides_the_obsolete_hooks()
        {
            //Arrange
            var console = new AttachingConsole();
            var root = new RootCommand(console);

            //Act
            var engine = new CommandEngine(root);

            //Assert
            console.AttachedRootCommand.Should().BeSameAs(root);
            console.AttachedEngine.Should().BeSameAs(engine);
        }

        private class AttachingConsole : TestConsole
        {
            public AttachingConsole()
                : base(new FakeConsoleManager())
            {
            }

            public IRootCommand AttachedRootCommand { get; private set; }
            public CommandEngine AttachedEngine { get; private set; }

            public override void Attach(IRootCommand command)
            {
                AttachedRootCommand = command;
            }

            public override void Attach(CommandEngine commandEngine)
            {
                AttachedEngine = commandEngine;
            }
        }
#pragma warning restore CS0618, CS0672

        private class ListeningConsole : TestConsole, IListeningConsole
        {
            public ListeningConsole()
                : base(new FakeConsoleManager())
            {
            }

            public IRootCommand RootCommand { get; private set; }
            public CancellationToken StopToken { get; private set; }

            public void StartListening(IRootCommand rootCommand, CancellationToken stopToken)
            {
                RootCommand = rootCommand;
                StopToken = stopToken;
            }
        }
    }
}
