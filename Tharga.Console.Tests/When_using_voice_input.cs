using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using AwesomeAssertions;
using Tharga.Console.Entities;
using Tharga.Console.Helpers;
using Tharga.Console.Voice;
using Xunit;

namespace Tharga.Console.Tests
{
    public class When_using_voice_input
    {
        private static readonly string[] Commands = { "help", "some list" };

        [Fact]
        public void Should_listen_for_the_commands_at_the_prompt()
        {
            //Act
            var grammar = VoiceGrammar.For(new InputState(InputKind.Prompt, null), () => Commands);

            //Assert
            grammar.Phrases.Should().Equal(Commands);
            grammar.Dictation.Should().BeFalse();
        }

        [Fact]
        public void Should_listen_for_the_commands_while_no_input_is_read()
        {
            //Act
            var grammar = VoiceGrammar.For(InputState.None, () => Commands);

            //Assert
            grammar.Phrases.Should().Equal(Commands);
        }

        [Fact]
        public void Should_listen_for_the_options_and_tab_cancel_and_escape_during_a_query_with_options()
        {
            //Act
            var grammar = VoiceGrammar.For(new InputState(InputKind.Options, new[] { "A", "BB" }), () => Commands);

            //Assert
            grammar.Phrases.Should().Equal("A", "BB", "Tab", "Cancel", "Escape");
            grammar.Dictation.Should().BeFalse();
        }

        [Fact]
        public void Should_listen_for_any_words_and_cancel_and_escape_during_a_query_for_free_text()
        {
            //Act
            var grammar = VoiceGrammar.For(new InputState(InputKind.Free, null), () => Commands);

            //Assert
            grammar.Phrases.Should().Equal("Cancel", "Escape");
            grammar.Dictation.Should().BeTrue();
        }

        [Theory]
        [InlineData("Options", "Tab", "press Tab")]
        [InlineData("Options", "cancel", "press Escape")]
        [InlineData("Options", "BB", "enter BB")]
        [InlineData("Free", "Escape", "press Escape")]
        [InlineData("Free", "Tab", "enter Tab")]
        [InlineData("Free", "some words", "enter some words")]
        [InlineData("Prompt", "some list", "enter some list")]
        [InlineData("Prompt", "Cancel", "enter Cancel")]
        public void Should_hand_what_was_said_to_the_input(string kind, string said, string expected)
        {
            //Arrange
            var keys = new RecordingKeys();
            var voiceInput = new VoiceInput(new ScriptedRecognizer(), keys, () => Commands) { State = new InputState((InputKind)Enum.Parse(typeof(InputKind), kind), new[] { "A", "BB" }) };

            //Act
            voiceInput.Handle(said);

            //Assert
            keys.Actions.Should().Equal(expected);
        }

        [Fact]
        public void Should_load_the_grammar_again_when_the_input_changes()
        {
            //Arrange
            var recognizer = new ScriptedRecognizer();
            var voiceInput = new VoiceInput(recognizer, new RecordingKeys(), () => Commands);
            using var cancellation = new CancellationTokenSource();
            recognizer.Script(() => voiceInput.State = new InputState(InputKind.Options, new[] { "A" }))
                .Script(() => voiceInput.State = new InputState(InputKind.Free, null))
                .Script(() => cancellation.Cancel());

            //Act
            voiceInput.Run(cancellation.Token);

            //Assert
            recognizer.Loaded.Should().HaveCount(3);
            recognizer.Loaded[0].Phrases.Should().Equal(Commands);
            recognizer.Loaded[1].Phrases.Should().Equal("A", "Tab", "Cancel", "Escape");
            recognizer.Loaded[2].Dictation.Should().BeTrue();
        }

        [Fact]
        public void Should_answer_what_was_said_before_listening_again()
        {
            //Arrange
            var events = new List<string>();
            var recognizer = new ScriptedRecognizer(events);
            var voiceInput = new VoiceInput(recognizer, new RecordingKeys(events), () => Commands, recognized: text => events.Add($"speak {text}"));
            using var cancellation = new CancellationTokenSource();
            recognizer.Say("help").Script(() => cancellation.Cancel());

            //Act
            voiceInput.Run(cancellation.Token);

            //Assert
            events.Should().Equal("listen", "enter help", "speak help", "listen");
        }

        [Fact]
        public void Should_ignore_speech_while_not_listening()
        {
            //Arrange
            var keys = new RecordingKeys();
            var recognizer = new ScriptedRecognizer();
            var voiceInput = new VoiceInput(recognizer, keys, () => Commands, isListening: () => false);
            using var cancellation = new CancellationTokenSource();
            recognizer.Say("help").Script(() => cancellation.Cancel());

            //Act
            voiceInput.Run(cancellation.Token);

            //Assert
            keys.Actions.Should().BeEmpty();
        }

        [Fact]
        public async Task Should_stop_listening_when_cancelled()
        {
            //Arrange
            var voiceInput = new VoiceInput(new SilentRecognizer(), new RecordingKeys(), () => Commands);
            using var cancellation = new CancellationTokenSource();
            var listening = Task.Run(() => voiceInput.Run(cancellation.Token), TestContext.Current.CancellationToken);

            //Act
            cancellation.Cancel();

            //Assert
            var finished = await Task.WhenAny(listening, Task.Delay(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken));
            finished.Should().BeSameAs(listening);
        }

        [Fact]
        public void Should_answer_a_query_with_options_with_the_option_that_was_said()
        {
            //Act
            var answer = Query(new CommandTreeNode<string>(new[] { new CommandTreeNode<string>("a", "A"), new CommandTreeNode<string>("b", "BB") }), voiceInput =>
            {
                voiceInput.State.Kind.Should().Be(InputKind.Options);
                voiceInput.Handle("BB");
            });

            //Assert
            answer.Should().Be("b");
        }

        [Fact]
        public void Should_leave_a_query_for_free_text_when_cancel_is_said()
        {
            //Act
            var act = () => Query<string>(null, voiceInput =>
            {
                voiceInput.State.Kind.Should().Be(InputKind.Free);
                voiceInput.Handle("Cancel");
            });

            //Assert
            act.Should().Throw<CommandEscapeException>();
        }

        [Fact]
        public void Should_say_what_the_input_reads()
        {
            //Arrange
            var console = new TestConsole(new FakeConsoleManager());
            var options = new CommandTreeNode<string>(new[] { new CommandTreeNode<string>("a", "A") });

            //Act
            var prompt = new InputInstance(console, Constants.Prompt, null, CancellationToken.None).GetInputState(options);
            var query = new InputInstance(console, "Id", null, CancellationToken.None).GetInputState(options);
            var password = new InputInstance(console, "Password", '*', CancellationToken.None).GetInputState(options);
            var free = new InputInstance(console, "Name", null, CancellationToken.None).GetInputState<string>(null);

            //Assert
            prompt.Kind.Should().Be(InputKind.Prompt);
            query.Kind.Should().Be(InputKind.Options);
            query.Options.Should().Equal("A");
            password.Kind.Should().Be(InputKind.Free);
            free.Kind.Should().Be(InputKind.Free);
        }

        private static T Query<T>(CommandTreeNode<T> selection, Action<VoiceInput> speak)
        {
            using var stopPump = new ManualResetEventSlim();
            var keyInputEngine = new KeyInputEngine(() =>
            {
                stopPump.Wait();
                throw new OperationCanceledException();
            });
            var console = new TestConsole(new FakeConsoleManager(keyInputEngine));
            var voiceInput = new VoiceInput(new SilentRecognizer(), new KeyInputEngineVoiceKeys(keyInputEngine), () => Commands);
            using var reading = new ManualResetEventSlim();
            console.InputStateChanged += (_, state) =>
            {
                voiceInput.State = state;
                if (state.Kind != InputKind.None) reading.Set();
            };

            try
            {
                var query = Task.Run(() => new InputInstance(console, "Id", null, CancellationToken.None).ReadLine(selection, true));
                reading.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
                speak(voiceInput);
                query.Wait(TimeSpan.FromSeconds(10)).Should().BeTrue();
                return query.Result;
            }
            catch (AggregateException exception) when (exception.InnerException != null)
            {
                throw exception.InnerException;
            }
            finally
            {
                stopPump.Set();
            }
        }

        private class RecordingKeys : IVoiceKeys
        {
            public RecordingKeys(List<string> actions = null)
            {
                Actions = actions ?? new List<string>();
            }

            public List<string> Actions { get; }

            public void Enter(string text)
            {
                Actions.Add($"enter {text}");
            }

            public void Press(ConsoleKey key)
            {
                Actions.Add($"press {key}");
            }
        }

        private class ScriptedRecognizer : ISpeechRecognizer
        {
            private readonly ConcurrentQueue<Func<string>> _script = new ConcurrentQueue<Func<string>>();
            private readonly List<string> _events;

            public ScriptedRecognizer(List<string> events = null)
            {
                _events = events;
            }

            public List<VoiceGrammar> Loaded { get; } = new List<VoiceGrammar>();

            public ScriptedRecognizer Say(string text)
            {
                _script.Enqueue(() => text);
                return this;
            }

            public ScriptedRecognizer Script(Action action)
            {
                _script.Enqueue(() =>
                {
                    action();
                    return null;
                });
                return this;
            }

            public void Load(VoiceGrammar grammar)
            {
                Loaded.Add(grammar);
            }

            public string Recognize(TimeSpan timeout)
            {
                _events?.Add("listen");
                return _script.TryDequeue(out var next) ? next() : throw new InvalidOperationException("The script has run out.");
            }
        }

        private class SilentRecognizer : ISpeechRecognizer
        {
            public void Load(VoiceGrammar grammar)
            {
            }

            public string Recognize(TimeSpan timeout)
            {
                Thread.Sleep(10);
                return null;
            }
        }
    }
}
