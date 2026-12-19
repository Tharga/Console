using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Tharga.Console.Interfaces;

namespace Tharga.Console.Commands.Base
{
    public abstract class ContainerCommandBase : CommandBase, IContainerCommand
    {
        private const string DetailsKeyword = "details";
        private const string DetailsSuffix = " " + DetailsKeyword;

        private readonly List<ICommand> _subCommands = new List<ICommand>();
        protected readonly List<Tuple<Type, Type>> SubCommandTypes = new List<Tuple<Type, Type>>();

        public IEnumerable<ICommand> SubCommands => _subCommands.OrderBy(x => x.Name);

        public event EventHandler<CommandRegisteredEventArgs> CommandRegisteredEvent;

        protected ContainerCommandBase(string name, string description = null, bool visible = true)
            : base(name, description, visible)
        {
        }

        public override IEnumerable<HelpLine> HelpText { get { yield break; } }

        protected virtual IEnumerable<string> CommandKeys
        {
            get
            {
                foreach (var sub in _subCommands)
                {
                    foreach (var name in sub.Names)
                    {
                        if (this is RootCommandBase)
                        {
                            yield return "help";
                        }

                        yield return name;

                        var subContainer = sub as ContainerCommandBase;
                        if (subContainer == null) continue;
                        yield return name + " help";
                        var commandKeys = subContainer.CommandKeys;
                        foreach (var key in commandKeys)
                        {
                            yield return $"{name} {key}";
                        }
                    }
                }
            }
        }

        protected void RegisterCommand<T>()
        {
            SubCommandTypes.Add(new Tuple<Type, Type>(typeof(T), null));
        }

        protected void RegisterCommand<T, TContainer>()
            where TContainer : IContainerCommand
        {
            SubCommandTypes.Add(new Tuple<Type, Type>(typeof(T), typeof(TContainer)));
        }

        protected void RegisterCommand(Type type)
        {
            SubCommandTypes.Add(new Tuple<Type, Type>(type, null));
        }

        protected void RegisterCommand(ICommand command)
        {
            if (command.Names.Any(x => GetCommand(x) != null)) throw new CommandAlreadyRegisteredException(command.Name, Name);
            _subCommands.Add(command);

            command.WriteEvent += OnOutputEvent;

            CommandRegisteredEvent?.Invoke(this, new CommandRegisteredEventArgs(command));
        }

        public void UnregisterCommand(string commandName)
        {
            _subCommands.RemoveAll(x => string.Compare(x.Name, commandName, StringComparison.InvariantCultureIgnoreCase) == 0);
            _subCommands.RemoveAll(x => x.Names.Any(y => string.Compare(y, commandName, StringComparison.InvariantCultureIgnoreCase) == 0));
        }

        protected ICommand GetCommand(string commandName)
        {
            return _subCommands.FirstOrDefault(x => string.Compare(x.Name, commandName, StringComparison.InvariantCultureIgnoreCase) == 0 || x.Names.Any(y => string.Compare(y, commandName, StringComparison.InvariantCultureIgnoreCase) == 0));
        }

        protected override ICommand GetHelpCommand(string paramList)
        {
            if (paramList == DetailsSuffix)
            {
                return BuildHelpCommand(this, true, null, true);
            }

            var command = GetSubCommand(paramList, out var subCommand, out _, out var parentReason);
            if (command == null)
            {
                return BuildUnknownCommandHelp(paramList?.Replace(DetailsSuffix, string.Empty));
            }

            return BuildHelpCommand(command, subCommand != null && subCommand.EndsWith(DetailsKeyword), parentReason, false);
        }

        private ICommand GetHelpCommand(string[] path)
        {
            var command = FindCommand(path);
            return command == null
                ? BuildUnknownCommandHelp(path.ToParamString())
                : BuildHelpCommand(command, false, null, false);
        }

        private ICommand FindCommand(IEnumerable<string> path)
        {
            ICommand command = this;
            foreach (var name in path)
            {
                command = (command as ContainerCommandBase)?.GetCommand(name);
                if (command == null) return null;
            }

            return command;
        }

        private HelpCommand BuildUnknownCommandHelp(string name)
        {
            var helpCommand = new HelpCommand(RootCommand.Console);
            helpCommand.AddLine($"There is no command named '{name}', cannot help with that.", foreColor: ConsoleColor.Yellow);
            return helpCommand;
        }

        private HelpCommand BuildHelpCommand(ICommand command, bool details, string parentReason, bool showHidden)
        {
            var helpCommand = new HelpCommand(RootCommand.Console);

            if (command.Name == "root")
            {
                var assembly = Assembly.GetEntryAssembly();
                helpCommand.AddTitle($"Application {assembly?.GetName().Name ?? "main"} help.");
                helpCommand.AddLine($"Version {assembly?.GetName().Version}");
            }
            else
            {
                helpCommand.AddTitle($"Help for command {command.Name}.");
                helpCommand.AddLine(command.Description);
            }

            if (command.CanExecute(out var reasonMessage) && parentReason != null)
            {
                reasonMessage = parentReason;
            }

            if (details)
            {
                if (!string.IsNullOrEmpty(reasonMessage))
                {
                    helpCommand.AddLine(string.Empty);
                    helpCommand.AddLine("This command can currently not be executed.", foreColor: ConsoleColor.Yellow);
                    helpCommand.AddLine(reasonMessage, foreColor: ConsoleColor.Yellow);
                }

                if (command.HelpText.Any())
                {
                    foreach (var helpText in command.HelpText)
                    {
                        helpCommand.AddLine(helpText.Text, foreColor: helpText.ForeColor);
                    }
                }

                if (command.Name == "root")
                {
                    helpCommand.AddLine(string.Empty);
                    helpCommand.AddTitle("How to use help.");
                    helpCommand.AddLine("Use the parameter -? at the end of any command to get more details.");
                    helpCommand.AddLine("It is also possible to type 'help [command]' to get details.");

                    //helpCommand.AddLine(string.Empty);
                    //helpCommand.AddLine("Application parameters.", foreColor: ConsoleColor.DarkCyan);
                    //helpCommand.AddLine("");

                    //helpCommand.AddLine(string.Empty);
                    //helpCommand.AddLine("More details.", foreColor: ConsoleColor.DarkCyan);
                    //helpCommand.AddLine("Visit https://github.com/poxet/tharga-console.");

                    helpCommand.AddLine(string.Empty);
                    helpCommand.AddTitle("Switches:");
                    helpCommand.AddLine("/c Keeps the console open when parameters are sent to the console.");
                    helpCommand.AddLine("/e Keeps the console open when parameters are sent to the console and something goes wrong.");
                    helpCommand.AddLine("/r Resets settings.");
                }
            }
            else if (command.HelpText.Any())
            {
                if (command.Name == "root")
                {
                    helpCommand.AddLine("Type \"help\" for more information.", foreColor: ConsoleColor.DarkYellow);
                }
                else
                {
                    helpCommand.AddLine($"Type \"{command.Name} -?\" for more information.", foreColor: ConsoleColor.DarkYellow);
                }
            }

            if (command is ContainerCommandBase containerCommand)
            {
                ShowSubCommandHelp(containerCommand._subCommands, helpCommand, reasonMessage, showHidden);
            }

            if (command.Names.Count() > 1)
            {
                helpCommand.AddLine(string.Empty);
                helpCommand.AddLine("Alternative names:", foreColor: ConsoleColor.DarkCyan);
                foreach (var name in command.Names)
                {
                    helpCommand.AddLine($"{name}");
                }
            }

            return helpCommand;
        }

        private void ShowSubCommandHelp(IEnumerable<ICommand> subCommands, HelpCommand helpCommand, string parentReasonMesage, bool showHidden)
        {
            var anyHidden = false;
            var arr = subCommands as ICommand[] ?? subCommands.ToArray();

            var actionCommands = arr.Where(x => x is ActionCommandBase).ToArray();
            var containerCommands = arr.Where(x => x is ContainerCommandBase).ToArray();

            var padLength = containerCommands.Max(x => x.Name.Length, 0).Max(actionCommands.Max(x => x.Name.Length, 0));

            if (containerCommands.Any(x => x.IsVisible || showHidden))
            {
                helpCommand.AddLine(string.Empty);
                helpCommand.AddLine($"Sections for {Name}:", foreColor: ConsoleColor.DarkCyan);
                foreach (var command in containerCommands)
                {
                    if (command.IsVisible || showHidden)
                    {
                        var hidden = command.IsVisible ? "" : "*";
                        if (!command.IsVisible) anyHidden = true;
                        helpCommand.AddLine($"{(hidden + command.Name).PadStringAfter(padLength)} {command.Description}", () =>
                        {
                            var canExecute = command.CanExecute(out _);
                            if (canExecute && !string.IsNullOrEmpty(parentReasonMesage))
                            {
                                return false;
                            }
                            return canExecute;
                        });
                    }
                }
            }

            if (actionCommands.Any(x => x.IsVisible || showHidden))
            {
                helpCommand.AddLine(string.Empty);
                helpCommand.AddLine($"Commands for {Name}:", foreColor: ConsoleColor.DarkCyan);
                foreach (var command in actionCommands)
                {
                    if (command.IsVisible || showHidden)
                    {
                        var hidden = command.IsVisible ? "" : "*";
                        if (!command.IsVisible) anyHidden = true;
                        helpCommand.AddLine($"{(hidden + command.Name).PadStringAfter(padLength)} {command.Description}", () =>
                        {
                            var canExecute = command.CanExecute(out _);
                            if (canExecute && !string.IsNullOrEmpty(parentReasonMesage))
                            {
                                return false;
                            }
                            return canExecute;
                        });
                    }
                }
            }

            if (anyHidden)
            {
                helpCommand.AddLine(string.Empty);
                helpCommand.AddLine("* = Hidden command");
            }
        }

        public override bool CanExecute(out string reasonMessage)
        {
            if (!_subCommands.Any(x => x.CanExecute(out _)))
            {
                reasonMessage = "There are no executable subcommands.";
                return false;
            }

            return base.CanExecute(out reasonMessage);
        }

        protected internal ICommand GetSubCommand(string entry, out string subCommand, out bool typeRegistration)
        {
            return GetSubCommand(entry, out subCommand, out typeRegistration, out _);
        }

        // parentReason is why a container above the action command found cannot execute it now, or null when nothing blocks it.
        internal ICommand GetSubCommand(string entry, out string subCommand, out bool typeRegistration, out string parentReason)
        {
            typeRegistration = false;
            subCommand = null;
            parentReason = null;

            if (string.IsNullOrEmpty(entry))
            {
                return this;
            }

            var arr = entry.Split(' ');
            if (arr.Length > 1) subCommand = entry.Substring(entry.IndexOf(' ') + 1);
            var name = arr[0].ToLower();

            if (string.Compare("help", name, StringComparison.CurrentCultureIgnoreCase) == 0)
            {
                return GetHelpCommand(subCommand + DetailsSuffix);
            }
            else if (entry.EndsWith("-?") || entry.EndsWith("/?") || entry.EndsWith("--help"))
            {
                entry = entry.Replace("-?", string.Empty);
                entry = entry.Replace("/?", string.Empty);
                entry = entry.Replace("--help", string.Empty);
                return GetHelpCommand(entry.Trim() + DetailsSuffix);
            }

            //Look for a command registered in current list
            var command = _subCommands.FirstOrDefault(y => y.Names.Any(x => string.Compare(x, name, StringComparison.InvariantCultureIgnoreCase) == 0));
            if (command == null) return null;

            if (!(command is ContainerCommandBase containerCommandBase))
            {
                typeRegistration = SubCommandTypes.Any(x => x.Item1 == command.GetType());
                return command;
            }

            //If there is a command, take the next parameter and look for a sub-command
            var x1 = containerCommandBase.GetSubCommand(subCommand, out var nextSub, out typeRegistration, out parentReason);
            if (x1 == null) return containerCommandBase; //If there is no sub-command, return the command found
            subCommand = nextSub;
            if (x1 is ActionCommandBase && parentReason == null && !command.CanExecute(out var reasonMessage))
            {
                parentReason = $"{reasonMessage} Inherited by parent.";
            }

            return x1;
        }

        public override void Invoke(string[] param)
        {
            var path = (param ?? Array.Empty<string>()).Where(x => !string.IsNullOrEmpty(x)).ToArray();

            if (!CanExecute(out var reasonMessage))
            {
                OutputWarning(GetCanExecuteFailMessage(reasonMessage));
                GetHelpCommand(path).Invoke(param);
            }
            else if (path.Length == 0)
            {
                GetHelpCommand(path).Invoke(param);
            }
            else
            {
                OutputWarning($"Unknown sub command '{path.ToParamString()}', for {Name}.");
            }
        }

        protected void OnOutputEvent(object sender, WriteEventArgs e)
        {
            RootCommand.Console.Output(e);
        }

        protected internal override void Attach(RootCommandBase rootCommand, List<Tuple<Type, Type>> subCommandTypes)
        {
            base.Attach(rootCommand, null);

            subCommandTypes = SubCommandTypes.Union(subCommandTypes ?? new List<Tuple<Type, Type>>()).ToList();
            var subCommandsToPassOn = new List<Tuple<Type, Type>>();

            if (subCommandTypes.Any())
            {
                if (RootCommand.GetCommandResolver() == null) throw new InvalidOperationException("No CommandResolver has been defined in the root command.");

                foreach (var subCommandType in subCommandTypes)
                {
                    if (subCommandType.Item2 == null || subCommandType.Item2 == GetType())
                    {
                        var command = RootCommand.GetCommandResolver().Resolve(subCommandType.Item1);
                        RegisterCommand(command);
                    }
                    else if (subCommandType.Item2 != null)
                    {
                        subCommandsToPassOn.Add(subCommandType);
                    }
                }
            }

            foreach (var cmd in SubCommands)
            {
                var c = cmd as CommandBase;
                c?.Attach(rootCommand, subCommandsToPassOn);
            }
        }
    }
}