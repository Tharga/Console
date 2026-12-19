using System.Linq;
using AwesomeAssertions;
using Tharga.Console.Commands;
using Tharga.Console.Commands.Base;
using Xunit;

namespace Tharga.Console.Tests
{
    public class When_a_container_is_invoked
    {
        private readonly FakeConsoleManager _consoleManager = new FakeConsoleManager();
        private readonly RootCommand _root;
        private readonly AccountCommand _account = new AccountCommand();

        public When_a_container_is_invoked()
        {
            _root = new RootCommand(new TestConsole(_consoleManager));
            _root.RegisterCommand(_account);
            _ = new CommandEngine(_root);
        }

        [Fact]
        public void Should_show_its_help_without_a_sub_command()
        {
            //Act
            _root.Execute("account");

            //Assert
            Output().Should().Contain("Help for command account.");
            Output().Should().Contain(x => x.StartsWith("list"));
        }

        [Fact]
        public void Should_show_its_help_when_every_parameter_is_empty()
        {
            //Act
            _account.Invoke(new[] { string.Empty, null });

            //Assert
            Output().Should().Contain("Help for command account.");
        }

        [Fact]
        public void Should_name_an_unknown_sub_command()
        {
            //Act
            _root.Execute("account nothing");

            //Assert
            Output().Last().Should().Be("Unknown sub command 'nothing', for account.");
        }

        [Fact]
        public void Should_quote_an_unknown_sub_command_with_a_space()
        {
            //Act
            _account.Invoke(new[] { "no thing" });

            //Assert
            Output().Last().Should().Be("Unknown sub command '\"no thing\"', for account.");
        }

        [Fact]
        public void Should_say_why_it_cannot_execute_and_show_its_help()
        {
            //Arrange
            _account.LoggedIn = false;

            //Act
            _root.Execute("account");

            //Assert
            Output().Should().Contain("You cannot execute account command. Log in first.");
            Output().Should().Contain("Help for command account.");
        }

        [Fact]
        public void Should_say_why_it_cannot_execute_and_that_an_unknown_sub_command_has_no_help()
        {
            //Arrange
            _account.LoggedIn = false;

            //Act
            _root.Execute("account nothing");

            //Assert
            Output().Should().Contain("You cannot execute account command. Log in first.");
            Output().Last().Should().Be("There is no command named 'nothing', cannot help with that.");
        }

        [Fact]
        public void Should_show_the_help_of_a_sub_command_named_in_the_parameters_when_it_cannot_execute()
        {
            //Arrange
            _account.LoggedIn = false;

            //Act
            _account.Invoke(new[] { "list" });

            //Assert
            Output().Should().Contain("You cannot execute account command. Log in first.");
            Output().Should().Contain("Help for command list.");
        }

        private string[] Output()
        {
            return _consoleManager.LineOutput.Where(x => !string.IsNullOrEmpty(x)).Select(x => x.TrimEnd()).ToArray();
        }

        private class AccountCommand : ContainerCommandBase
        {
            public AccountCommand()
                : base("account")
            {
                RegisterCommand(new DocumentedAction());
            }

            public bool LoggedIn { get; set; } = true;

            public override bool CanExecute(out string reasonMessage)
            {
                if (!LoggedIn)
                {
                    reasonMessage = "Log in first.";
                    return false;
                }

                return base.CanExecute(out reasonMessage);
            }
        }

        private class DocumentedAction : ActionCommandBase
        {
            public DocumentedAction()
                : base("list", "Lists the accounts.")
            {
            }

            public override System.Collections.Generic.IEnumerable<Entities.HelpLine> HelpText { get { yield return new Entities.HelpLine("Some help text."); } }

            public override void Invoke(string[] param)
            {
            }
        }
    }
}
