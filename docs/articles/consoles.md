# Consoles

Tharga.Console writes through an `IConsole` abstraction instead of `System.Console` directly. That makes it easy to swap rendering — interactive terminal, event stream, test sink, voice, or even multiple targets at once.

## The built-in implementations

| Console | Package | When to use |
|---|---|---|
| `ClientConsole` | `Tharga.Console` | The default — regular interactive use. Wraps `System.Console`. |
| `EventConsole` | `Tharga.Console.Standard` | Raise `OutputEvent` events instead of writing to a stream. Useful for forwarding to a UI or logger. |
| `ActionConsole` | `Tharga.Console.Standard` | Invoke a delegate (`Action<IActionConsoleOutput>`) for every output. The minimal "plug your own sink" option. A configuration passed to it is applied as for `ClientConsole`. |
| `AggregateConsole` | `Tharga.Console.Standard` | Compose two or more consoles; every write goes to all of them. Pair `ClientConsole` with `EventConsole` to render *and* forward. |
| `NullConsole` | `Tharga.Console.Standard` | Drops every write, and has no keys to read: reading a key waits until the read is cancelled. Useful in tests where you don't want to mock anything. |
| `VoiceConsole` | `Tharga.Console.Speech` | Extends `ClientConsole` with `System.Speech` voice input. Windows only. |

Changed in 4.3: reading a key from `NullConsole` waits until the cancellation token passed to `ReadKey` is cancelled, then throws `OperationCanceledException`, so a query on it ends with an empty entry when the engine stops. It used to return a space at once, and a query on it never ended.

## Choosing one

`ClientConsole` is the right default. The others are useful when you need something specific:

```csharp
// Forward all output to an event subscriber AND render it on screen.
using var ui = new ClientConsole();
using var stream = new EventConsole();
using var console = new AggregateConsole(ui, stream);

stream.OutputEvent += (sender, e) => _telemetry.Track(e.Message, e.Level);

var command = new RootCommand(console);
var engine = new CommandEngine(command);
engine.Start(args);
```

## Output methods

Every `ConsoleBase` (and therefore every implementation above) exposes the same set of methods:

```csharp
console.OutputInformation("Started.");
console.OutputWarning("Cache miss — fetching from upstream.");
console.OutputError("Connection refused.");
console.OutputEvent("User signed in.");
console.OutputHelp("Type 'help' for the command list.");
console.OutputDefault("Plain text, no level.");
```

The `OutputLevel` enum (passed via `WriteEventArgs` to event subscribers) is the same enum the colored output uses, so subscribers can branch on severity.

## Where output goes on the screen

Output never lands in the prompt. The prompt and whatever has been typed move down, and the output is written above them:

- **With a line feed** (the default), the output is a line of its own.
- **Without a line feed** (`new WriteEventArgs(text, lineFeed: false)`), the output starts a line that the next output without a line feed continues, which is what a progress indicator needs. Output with a line feed ends that line.
- **With a tag** (`new WriteEventArgs(text, tag: "progress")`), the line can be updated later: output with the same tag and no line feed is added to the end of that line, wherever it is on the screen by then. If the update needs more lines, everything below the tagged line moves down instead of being overwritten.

```csharp
console.Output(new WriteEventArgs("Downloading", tag: "download"));
console.OutputInformation("Other output can arrive in between.");
console.Output(new WriteEventArgs(" 50%", lineFeed: false, tag: "download"));
```

Changed in 4.5: output without a line feed and without a tag used to be written at the cursor, which during a prompt is inside the input line. An update to a tagged line that wrapped onto a new line overwrote the line below it when other output had been written in between.

## Text written to System.Console

The consoles that wrap `System.Console` (all of the above except `NullConsole`) take over its standard output and standard error. Text written with `Console.Write`, `Console.WriteLine` or `Console.Error.WriteLine`, by your code or by a library, goes through the console like any other output instead of breaking into the prompt. Standard error is shown at the `Error` level.

As on a plain console, `Console.Write` continues where the previous write ended, and `Console.WriteLine` ends the line, so `Console.Write("a"); Console.WriteLine("b");` shows `ab` on one line. Output from other sources that arrives in between is written below that line and does not interrupt it.

Changed in 4.5: `Console.WriteLine("abc"); Console.Write(".");` used to show `abc.` on one line, and `Console.Write("a"); Console.WriteLine("b");` showed `a` and `b` on separate lines.

## Voice input

`VoiceConsole` listens through the default microphone and hands what it recognises to the input, as if it had been typed. What it listens for follows what the input is reading:

| The input reads | Say |
|---|---|
| The command prompt | A command, for example `help` or `some list`. |
| A query with options | One of the options, `Tab` to step through them, or `Cancel` or `Escape`. |
| A query for free text | Any words, or `Cancel` or `Escape`. |

Listening stops when the command engine stops or the console is disposed. With `OnlyActiveWhenInFocus`, speech is ignored while the console window does not have focus. With `UseOutputSound`, the console says back what it recognised, and does not listen while it speaks.

Changed in 4.5: the console used to listen for commands only, also while a query was waiting, and kept listening after the engine stopped. `UseOutputSound` used to be on by default and listed the installed voices and spoke a greeting; it is now off by default and confirms what was recognised.

Changed in 4.6: listening starts when `CommandEngine.Start` runs. It used to start when the engine was created.

## Redirected standard input

The consoles that wrap `System.Console` read keys with `Console.ReadKey`, which cannot read from redirected standard input (piped input, many CI jobs and services). When keys cannot be read, the prompt or query ends with an error that says so, and `CommandEngine.Start` writes it and returns. Pass the commands as program arguments in that case.

Changed in 4.3: the console used to wait at its prompt without an error when keys could not be read.

## Disposing

All console implementations implement `IDisposable`. Wrap them in `using` (top-level statement) or `using (var ...)` (classic) — `Dispose` clears handlers, restores console colors, and releases speech resources where applicable.

## Plugging in your own

Implement `IConsole` and the matching `IConsoleManager` if you need full control. The simpler path is to subclass `ConsoleBase` — it already implements the public surface, and you only need to wire the underlying input/output. The in-repo `TestConsole` (in `Tharga.Console.Tests`) is a 15-line example you can copy.

A console that takes input from somewhere other than the keyboard, as `VoiceConsole` does, also implements `IListeningConsole`. When the engine starts, it calls `StartListening` with the root command, whose command tree says what to listen for, and a token that is cancelled when the engine stops:

```csharp
public class MyConsole : ClientConsole, IListeningConsole
{
    public void StartListening(IRootCommand rootCommand, CancellationToken stopToken)
    {
        // Start reading the other source here, and stop when stopToken is cancelled.
    }
}
```

Changed in 4.6: `IConsole.Attach(CommandEngine)` and `IConsole.Attach(IRootCommand)` are obsolete. The engine still calls them, so an override keeps working until they are removed in version 5. Move the code to `IListeningConsole.StartListening`.
