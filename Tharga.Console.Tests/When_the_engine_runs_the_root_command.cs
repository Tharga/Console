using System.Linq;
using System.Reflection;
using System.Threading;
using AwesomeAssertions;
using Tharga.Console.Commands;
using Tharga.Console.Commands.Base;
using Xunit;

namespace Tharga.Console.Tests
{
    public class When_the_engine_runs_the_root_command
    {
        [Fact]
        public void Should_keep_no_reference_from_any_command_to_the_engine()
        {
            //Arrange
            var commandTypes = typeof(CommandBase).Assembly.GetTypes().Where(x => typeof(CommandBase).IsAssignableFrom(x));

            //Act
            var engineFields = commandTypes
                .SelectMany(x => x.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                .Where(x => x.FieldType == typeof(CommandEngine))
                .Select(x => $"{x.DeclaringType?.Name}.{x.Name}");

            //Assert
            engineFields.Should().BeEmpty();
        }

        [Fact]
        public void Should_give_the_commands_the_cancellation_of_the_engine()
        {
            //Arrange
            using var cancellationTokenSource = new CancellationTokenSource();
            var command = new CancellationProbe();
            var root = new RootCommand(new TestConsole(new FakeConsoleManager()));
            root.RegisterCommand(command);
            _ = new CommandEngine(root, cancellationTokenSource);

            //Act
            cancellationTokenSource.Cancel();
            root.Execute("probe");

            //Assert
            command.WasCancelled.Should().BeTrue();
        }

        private class CancellationProbe : ActionCommandBase
        {
            public CancellationProbe()
                : base("probe")
            {
            }

            public bool WasCancelled { get; private set; }

            public override void Invoke(string[] param)
            {
                WasCancelled = CancellationToken.IsCancellationRequested;
            }
        }
    }
}
