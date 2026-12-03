# Features

[← Back to README](../README.md)

- [Capture](#capture)
- [Find](#find)
- [Read](#read)
- [Act](#act)
- [Explain with AI](#explain-with-ai)
- [Performance](#performance)

---

## Capture

- **Every log, from every thread.** Logs are read through `Application.logMessageReceivedThreaded`. Logs from background threads are queued and shown on the next Editor update, with the time they were written.
- **Compiler errors and warnings** come straight from the compilation pipeline, so they appear even when Unity doesn't send them as regular logs. Each assembly's results replace its previous ones, and a message that also arrives as a regular log is listed once.
- **Logs survive domain reloads** while the window is open: after a recompile and when entering Play Mode. Up to 10,000 logs are kept; the oldest are dropped in chunks of 1,000.
- **Context objects.** A log written with a context, such as `Debug.Log(message, gameObject)`, remembers that object.

## Find

- **Search** for plain text in messages and stack traces, ignoring case. The first match in each visible message is highlighted, except in messages with rich text tags.
- **Log level toggles** for info, warnings and errors, each with its count. Exceptions and failed asserts count as errors.
- **Sections** group logs by system and hide the ones you don't need:
  - A section matches by name, ignoring case and spaces, or by a regex.
  - Choose whether sections search the message, the stack trace or both, so a namespace or folder can be matched without tagging every log.
  - Sections are saved per project in a ScriptableObject, each with a color. While section filtering is on, matching rows show that color as a bar.
  - A popup turns sections on and off, with **Enable All** and **Disable All**. The toolbar shows how many are on, such as `SL (3/5)`.
  - An invalid regex logs a warning once and falls back to the section name.

  See [Section Filtering](section-filtering.md).
- **Collapse** groups logs with the same message and type and shows how many times each was logged. Optionally, the stack trace must match too.

## Read

- **Time column** showing time since startup (`mm:ss.mmm`), the local wall-clock time (`HH:mm:ss.fff`) or the frame number (`#1234`).
- **Display options:** 1 to 10 lines per log, a monospace font for messages and stack traces, and rich text on or off.
- **Stack trace panel** for the selected log, resizable by dragging. Lines with a file you can open are links.
- **Autoscroll** follows new logs while the list is at the bottom. Scrolling up pauses it, and scrolling back to the bottom resumes it.

## Act

- **Open the source** with a double-click, Enter or Return, or a click on a stack trace link:
  - It opens the first frame you can open, skipping Unity's logging frames.
  - Project paths (`Assets/`, `Packages/`) work, and so do absolute paths, such as code in a local package. Windows paths with a drive letter work too.
  - A compiler message opens its file at the reported line.
- **Select the context object** by clicking a log. A Component selects its GameObject, and an asset is pinged in the Project window.
- **Copy** the selected logs with Ctrl+C or Cmd+C. Stack traces are included only while **Stack Trace** is on, so you can copy a range of messages without them.
- **Select** with Shift-click for a range, Ctrl-click or Cmd-click to add or remove one log, and Ctrl+A or Cmd+A for all visible logs.
- **Delete** the selected logs with Delete (Backspace on a Mac) or **Edit > Delete**. In Collapse mode, the whole group is removed. Unity's Console keeps them.
- **Keyboard navigation:** arrows, Page Up and Page Down, Home and End, with Shift to extend the selection. The selection stays in view.
- **Error Pause** pauses Play Mode when an error, exception or failed assert is logged.
- **Clear** this window and Unity's Console together. Compiler errors stay until their code compiles, like in Unity's Console. Optionally clear on Play, on Build and on Recompile.
- **Recompile** all scripts from the toolbar, optionally after an asset refresh.

## Explain with AI

Optional. It appears when the [AI Providers](https://github.com/sgonzalezrozo/unity-ai-providers) package is installed; without it, the console doesn't change and has no dependency on it.

- **Exceptions only:** select an exception logged in the Editor (Edit Mode or Play Mode) and press **Explain with AI** in the stack trace panel's header. Warnings, errors and compiler messages don't get the button. Nothing is ever sent on its own.
- **The answer** streams into the panel in place of the stack trace: the probable cause, the responsible frame and a suggested fix. It's drawn as Markdown: bold titles, `code` in color, lists, and code blocks in a monospace font with their own **Copy** button. The `Assets/…cs:line` locations it names are links that open the code editor. **Copy** copies it, **Ask again** asks for a new one, and **Stack Trace** goes back.
- **What is sent:** the message, the stack trace, the Unity version and, for at most 6 frames in `Assets/`, the 15 lines before and after the frame's line. Nothing from `Packages/`, `Library/` or a file that isn't in the stack trace is read.
- **One click sends it:** the button sends the request right away. **What was sent** shows the exact text and the files it included.
- **Never send** lists folders under `Assets/` whose code is never sent, such as `Assets/Secrets`. It's set in the **What was sent** window, kept per project on this machine, and used from the next request on (**Ask again** rebuilds what's sent).
- **Paid once:** a finished answer is kept until Unity closes, so the same exception with the same code isn't sent again (the status line says "Saved answer: nothing was sent again"). **Clear saved answers** in Preferences > AI Providers forgets them, and that page also shows the tokens and bytes used per model. Editing the code around a frame changes what's sent, so it's asked again.
- **Setup:** the provider (Anthropic or OpenAI), the model and the API key are set in **Preferences > AI Providers**, never in the project. Pick a smaller model there, such as Claude Haiku 5.5, to spend less per explanation. Without a key, the button says how to add one.

Your code leaves the machine when you press **Send**: it goes over HTTPS to the provider you chose, under that provider's data policy. See AI Providers' [security notes](https://github.com/sgonzalezrozo/unity-ai-providers/blob/main/Documentation~/security.md).

## Performance

- The filtered list is cached, and new logs are filtered as they arrive instead of refiltering everything.
- Collapse groups logs with a lookup table, so turning it on with 10,000 logs doesn't freeze the Editor.
- Each log remembers which section it matched, and regexes are parsed once.
- Only the visible rows and stack trace lines are drawn.
- While logs arrive, the window repaints at most 30 times per second, and not at all when nothing changed.
