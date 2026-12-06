# WorkBuddy on the phone

PhoneBox can show, for each [WorkBuddy](https://workbuddy.com) chat that the agent sees, how far its task list has
got (`3/7`) and what its last turn changed (`3 files · +127 −40`). The agent reads each chat's own files under
`~/.workbuddy` — task lists, change records, session status and the chat transcripts — and with the usage switch on
the usage totals file — and never asks WorkBuddy for anything, never opens
`models.json`, and never sends anything back. The chat on the computer runs exactly as it does without PhoneBox.

It is off by default. Two switches live under **Settings › General › WorkBuddy**: **Show WorkBuddy sessions**
turns the rows on, and **Show task progress and what the last turn changed** adds the progress and
change summary. A separate **Show step and file names (they are read from your chat)** switch shares the running
step's subject and the names of the files a turn changed; without it, only the counts go out. **Steps on the session
row itself** chooses how much of a chat's step list the row draws: *Off* (the default: the count and the running step),
*Compact* (a bar with one segment per step in its state) or *Full* (every step with its state and, with the names
switch on, its name, under the row); with either of the last two the details panel lists the steps too. **Show token
and credit totals in the session details (today, this month, busiest models)** adds a usage card to a WorkBuddy chat's
details panel; it needs **Show WorkBuddy sessions** on too, since the card lives there. The PRIVACY row for WorkBuddy in
[PRIVACY.md](../PRIVACY.md) lists what the agent reads and what it does not.

## What it sends, and when

A chat is found in one of two ways, and the same chat is never counted twice. The status files WorkBuddy's CLI writes
to `~/.workbuddy/sessions` are read first, and a chat whose status row is listed wins: they carry the chat's process
id, which lets the agent drop a chat whose
process has exited. WorkBuddy 5.12 runs its daemon inside the desktop app instead of starting that CLI, so those files
can be days old while chats are being answered; the agent then also reads the chat transcripts under
`~/.workbuddy/projects/<workspace>/<sessionId>.jsonl` and shows a chat whose transcript moved in the last three hours.
A transcript carries no process id, so such a row stays *busy* while the transcript is recent — silence never
turns it into a finished turn — and it is dropped once the transcript stops moving for three hours. From a
transcript the agent decodes a window at the file's end (starting at 64 KiB and growing, only while no complete
record is in it, up to an 8 MiB tail cap) — the conversation is never shown, stored or sent — and takes the
workspace folder name out of the records it holds. Both kinds of row are keyed by the chat's own session id, which is how its task list and
change record are reached.

The task counts (`done`, `total`), the running step's subject when the second switch is on, and the change counts
for the last finished turn — with the changed file names added only when that same second switch is on. With **Steps
on the session row itself** set to *Compact* or *Full*, each chat also carries its step list: up to 50 steps, each with
its state, and its subject only when the second switch is on. The description on a step is parsed but not kept or sent, the diff text and
the tool's own summary sentence are parsed but not kept or sent, and the recorded file's full path stays on the computer — only its
own name leaves. The status row on the card turns from idle to busy while WorkBuddy is doing something the agent
can see, and back when it stops.

With the usage switch on, the agent reads the per-day and per-model aggregates in
`~/.workbuddy/model-usage-transcripts.json` and sends today's and this month's calls, tokens and credit, and the three
most-called models by name with their own totals. "Today" and "this month" follow the computer's local date. The
per-model totals are the file's own, which are not split by day, so the card labels them *all time*. Credit is shown as
the bare figure WorkBuddy writes, with the word *credits* as its unit. The file's per-project section names folders on
the computer and nothing from it is sent; a model name that looks like a local path is cut to its last part. The file
is parsed again only when its write time or size changes or the date turns, and a file over 4 MB is skipped unread.
With the switch off the file is not opened and the card is not drawn.

A row that is busy or unknown — for example, a chat whose status file does not say it has finished — does **not**
show a finish or failed toast. The toast only fires when the WorkBuddy file carries a `status` or `outcome` of
`completed`, `stopped` or `failed`. With WorkBuddy 5.11.3's files those fields are not written, so the rows say
honestly that they are busy or unknown, and reliable finish detection has its own line on the
[roadmap](ROADMAP.md#contributions-in-progress). When WorkBuddy writes such a state, the toast can fire from it without
a second source of truth.

## What it does not do

The session rows and the finish toast never answer a WorkBuddy prompt, never send it a tool call, never ask it to do or
stop anything, and never write to any file under `~/.workbuddy`. The chat on the computer is the only place WorkBuddy
runs.

Permission prompts are a separate, opt-in feature: with **Ask on the phone** and **Allow WorkBuddy approvals on the
phone** on, the phone can allow or deny them, and the installer adds a `PermissionRequest` hook to
`~/.workbuddy/settings.json`. See [AI agent permission prompts](GUIDE.md#ai-agent-permission-prompts).

**Always allow** is a further opt-in on top of those (Settings › General › WorkBuddy › *Offer Always allow on the
phone for requests that only read files on this computer*, off by default). With it on, the card of a request that
only reads files here (never a web fetch or search, a command, a file write, an MCP tool or a question) offers a
third button, which arms after
its countdown. A tap allows the request and remembers its workspace and tool in `~/.workbuddy/phonebox-always.json`,
the one file under `~/.workbuddy` PhoneBox writes besides the hook; later requests for that tool in that workspace are
allowed without a card. The file holds the workspace path, the tool name and the time, at most 256 pairs. The
settings section lists them under **Allowed always**, with **Forget** for one and **Forget all**, which deletes the
file. Turning the switch off stops applying the list and remembering anything new, without deleting it.

## Answering a form from the phone

While you are away, a chat may put up a form or a question (WorkBuddy's Elicitation) that just hangs the chat
until someone answers it. PhoneBox can show such a form on the phone: turn on **Answer WorkBuddy's forms on the
phone** (Settings › General › WorkBuddy, next to **Ask on the phone**; both switches must be on) and add the hook
to `~/.workbuddy/settings.json` by hand — a `command` hook under the event name `"Elicitation"` that posts to
`http://127.0.0.1:<agent port>/api/hooks/workbuddy/elicitation`. The hook is not installed for you: the shape of an
Elicitation entry in the settings file has no documented sample, so PhoneBox does not write one.

The shapes PhoneBox reads and prints are taken from the WorkBuddy 5.12.3 bundled engine — the
`executeElicitationHooks` step in `versions/5.12.3/resources/app.asar.unpacked/cli/dist/codebuddy-lite-wb.mjs` —
not from a wire capture. The hook receives the question as `message` and the form as `requested_schema`, and it
answers with `{"hookSpecificOutput":{"action":"accept","content":{…}}}`, the answer keyed by the schema field's
name. What the engine builds is a single-field form, and that is the form PhoneBox supports: one field of type
`string`, either with an `enum` of choices (the phone shows the choices, and the picked value goes back) or
without one (the phone offers a text field, and the typed text goes back). Anything else — no `requested_schema`,
an empty `properties` (the A2A approval form, which stays WorkBuddy's own dialog), more than one field, a field
that is not a string, an enum that is not a non-empty list of strings, oneOf and other forms not observed in the
engine — is not answered by PhoneBox.

What the phone sees is the question text and the labels of up to six choices — nothing else. No conversation
context, no prompt text, and no schema descriptions or the hook's other fields (the session id, the working
directory, the transcript path) ever leave the computer; the labels are also capped (80 characters). The answer
itself is never logged.

If no phone is there, the time runs out (the same **time to answer** as the permission prompts) or the form's
shape is not one PhoneBox reads, the hook prints no output: the engine treats an empty output as a malformed
answer and cancels the form, the chat does not hang, and the model carries on as if no input had arrived —
an unanswered card can never wedge the chat.
