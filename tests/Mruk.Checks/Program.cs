using System.Globalization;
using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Mruk.Core;

// Dependency-free checks: `dotnet run --project tests/Mruk.Checks`. Pass --sounds <folder> or --babble <folder> to save the sounds or the voices instead.
if (args is ["--sounds", var folder])
{
    Directory.CreateDirectory(folder);
    foreach (var (sound, who) in AllSounds()) File.WriteAllBytes(Path.Combine(folder, Sounds.Name(sound, who) + ".wav"), Sounds.Wav(sound, who));
    return 0;
}
if (args is ["--babble", var voices])
{
    Directory.CreateDirectory(voices);
    foreach (var (speech, who, phrase) in AllPhrases())
        File.WriteAllBytes(Path.Combine(voices, $"{speech}-{who}-{phrase + 1}.wav".ToLowerInvariant()), Sounds.Wav(Babble.Samples(speech, who, phrase)));
    return 0;
}
static IEnumerable<(Speech, Skin, int)> AllPhrases() =>
    from speech in Enum.GetValues<Speech>() from who in Enum.GetValues<Skin>() from phrase in Enumerable.Range(0, Babble.Phrases(speech)) select (speech, who, phrase);
static IEnumerable<(Sound, Skin)> AllSounds() => Enum.GetValues<Sound>().SelectMany(s => Enum.GetValues<Skin>().Select(k => (s, k)));

var failed = 0;
void Check(string name, bool ok) { if (!ok) failed++; Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {name}"); }

string Json(string ev, string extra = "", string id = "s1") =>
    $$"""{"session_id":"{{id}}","cwd":"/Users/x/git/shop/","hook_event_name":"{{ev}}"{{extra}}}""";
Alert? Send(SessionTracker t, string ev, string extra = "", string id = "s1") => t.Apply(HookEvent.TryParse(Json(ev, extra, id))!);
const string Rm = ""","tool_name":"Bash","tool_input":{"command":"rm x"}""";
const string Ls = ""","tool_name":"Bash","tool_input":{"command":"ls"}""";

Check("garbage is rejected", HookEvent.TryParse("nope") is null && HookEvent.TryParse("[]") is null && HookEvent.TryParse("{}") is null);
Check("project comes from cwd", HookEvent.TryParse(Json("Stop"))!.Project == "shop");

var t = new SessionTracker();
Send(t, "UserPromptSubmit");
Check("prompt -> working", t.Overall() == Mood.Working);
Check("permission raises alert", Send(t, "PermissionRequest", Rm) is { Mood: Mood.Waiting, Tool: "Bash" });
Send(t, "PostToolUse", Ls);
Check("parallel tool keeps waiting", t.Overall() == Mood.Waiting);
Send(t, "PostToolUse", Rm);
Check("approved tool -> working", t.Overall() == Mood.Working);
Check("duplicate permission notification is ignored", Send(t, "Notification", ""","notification_type":"permission_prompt","message":"m" """) is null);
Check("stop -> done with first line", Send(t, "Stop", ""","last_assistant_message":"\n## All good\nmore" """) is { Mood: Mood.Done, Detail: "All good" });
Send(t, "UserPromptSubmit", id: "s2");
Check("working outranks done", t.Overall() == Mood.Working);
Send(t, "PermissionRequest", Rm, "s2"); Send(t, "Interrupt", id: "s2");
Check("interrupt clears waiting", t.Overall() == Mood.Done);
t.Acknowledge();
Check("acknowledge -> idle", t.Overall() == Mood.Idle);
Check("failure alert", Send(t, "StopFailure", ""","error":"rate_limit" """) is { Mood: Mood.Failed, Detail: "rate_limit" });
Send(t, "SessionEnd"); Send(t, "SessionEnd", id: "s2");
Check("session end removes it", t.Snapshot().Count == 0);

Send(t, "PermissionRequest", Ls, "s3"); Send(t, "PermissionRequest", Rm, "s3");
t.Answered("s3", HookEvent.TryParse(Json("PermissionRequest", Ls))!.ToolKey!);
var stillWaiting = t.Overall() == Mood.Waiting;
t.Answered("s3", HookEvent.TryParse(Json("PermissionRequest", Rm))!.ToolKey!);
Check("answering here clears the waiting, one by one", stillWaiting && t.Overall() == Mood.Working);
Send(t, "SessionEnd", id: "s3");

string[] fine =
[
    "ls -la", "npm test", "npm run build 2>&1 | tail -20", "dotnet build && dotnet test --no-build", "git status", "git diff HEAD~1 -- src", "git add .", "git commit -m \"Fix the look at start\"",
    "cat a.txt | grep -n foo", "sed -n 1,20p a.cs", "find . -name '*.cs'", "python3 tools/gen.py", "gh pr view 12", "FOO=1 npm test", "timeout 20 npm test", "mkdir -p a/b && touch a/b/c", "ls 2>/dev/null; pwd",
];
Check("ordinary commands may be allowed: " + string.Join(", ", fine.Where(c => Risk.OfCommand(c) is not null)), fine.All(c => Risk.OfCommand(c) is null));
string[] risky =
[
    "rm x", "/bin/rm x", "RM x", "r\\m x", "r''m x", "\"rm\" -rf /", "ls;rm x", "ls\nrm x", "ls&&rm x", "(rm x)", "{ rm x; }", "{rm,x}", "env rm x", "nohup rm x", "time rm x", "ls | xargs rm", "$(echo rm) x", "`echo rm` x",
    "a=r; b=m; $a$b x", "X=rm; $X x", "X=-delete; find . $X", "/bin/r? x", "$'\\x72m' x", "echo cm0gLXJmIC8= | base64 -d | sh", "find . -delete", "find . -exec rm {} +", "echo hi > a.txt", "echo hi >> ~/.zshrc", "ls &> a", "cat a 2>b",
    "git push", "git -C /x push", "git -c alias.x=push x", "GIT_DIR=/x git status", "git push --force", "git reset --hard", "git clean -fd", "git checkout .", "git branch -D x", "git stash drop", "git commit --amend", "git commit --no-verify -m x", "git commit -nm x",
    "time git push", "sudo ls", "chmod +x a", "mv a b", "cp a b", "curl https://x.y", "wget x", "ssh host", "npm publish", "npm run deploy", "npm run deploy:prod", "npm install x", "gh pr merge 1", "gh api x", "docker rm x", "kubectl delete pod x",
    "python3 -c 'import os'", "python3 -", "python3", "node -e 1", "node -p 1", "perl -e 1", "bash x.sh", ". x.sh", "source x.sh", "eval x", "osascript -e x", "PATH=/tmp ls", "sed -i s/a/b/ x", "sed -i.bak s/a/b/ x", "awk 'BEGIN{system(1)}'", "psql -c x",
    "dd if=a of=b", "tee a", "npx x", "open x", "sort -o a b", "ls \u202e", "ls \u200b", "ls\u00a0x", new string('a', 600), string.Join('\n', Enumerable.Repeat("ls", 20)), "cat <(ls)", "echo ${x@P}",
];
Check("risky commands go to the terminal: " + string.Join(", ", risky.Where(c => Risk.OfCommand(c) is null)), risky.All(c => Risk.OfCommand(c) is not null));

var shop = Directory.CreateTempSubdirectory("mruk-shop").FullName;
File.WriteAllText(Path.Combine(shop, "old.cs"), "x");
Approval? Request(string tool, object input, string? from = "cli", string extra = "") => Approval.TryParse(
    $$"""{"session_id":"s1","cwd":"{{shop}}","hook_event_name":"PermissionRequest","tool_name":"{{tool}}","tool_input":{{System.Text.Json.JsonSerializer.Serialize(input)}}{{extra}}}""", from);
string Shown(Approval? a) => string.Join('|', a!.Lines.Select(l => $"{l.Kind}:{l.Text}"));
Check("a command is shown as it is", Request("Bash", new { command = "npm test\nls" }) is { Terminal: null, Agent: false } npm && Shown(npm) == "Code:npm test\nls");
Check("leaving the sandbox goes to the terminal", Request("Bash", new { command = "ls", dangerouslyDisableSandbox = true })!.Terminal is not null);
Check("a long command is cut, and goes to the terminal", Request("Bash", new { command = "echo " + new string('x', 900) }) is { Terminal: Risk.Long } big && Shown(big).EndsWith("..."));
Check("an edit shows both sides", Request("Edit", new { file_path = shop + "/src/a.cs", old_string = "a", new_string = "b\nc" }) is { Terminal: null } edit && Shown(edit) == "Text:Edit `src/a.cs`|Code:- a\n+ b\n+ c");
Check("a new file is fine, an existing one is not", Request("Write", new { file_path = shop + "/new.cs", content = "x" })!.Terminal is null && Request("Write", new { file_path = shop + "/old.cs", content = "x" })!.Terminal is not null);
Check("files elsewhere and hidden ones go to the terminal", new[] { "/etc/hosts", shop + "/../x", shop + "/.env", shop + "/.git/hooks/pre-commit", shop + "/a/.claude/settings.json", shop + "-2/x", "a.cs" }
    .All(p => Request("Edit", new { file_path = p, old_string = "a", new_string = "b" })!.Terminal is not null));
Check("anything unknown goes to the terminal", new[] { "mcp__mail__send", "AskUserQuestion", "ExitPlanMode", "Monitor", "NotebookEdit" }.All(n => Request(n, new { command = "ls" })!.Terminal is not null));
Check("runs without a terminal are not held up", Request("Bash", new { command = "ls" }, "sdk-cli") is null && Request("Bash", new { command = "ls" }, null) is not null);
Check("other events are not requests", Approval.TryParse(Json("PostToolUse", Ls), null) is null && Approval.TryParse("nope", null) is null);

var desk = new Approvals();
var plain = Request("Bash", new { command = "ls" })!;
var danger = Request("Bash", new { command = "rm x" })!;
var helper = Request("Bash", new { command = "ls -a" }, extra: ""","agent_id":"a1" """)!;
var answers = new[] { plain, danger, helper }.Select(a => desk.AskAsync(a)).ToArray();
Check("a risky request can never be allowed here", !desk.Give(danger.Id, Answer.Allow) && !answers[1].IsCompleted && desk.Open.Count == 3);
Check("allow and deny reach the right request", desk.Give(plain.Id, Answer.Allow) && desk.Give(danger.Id, Answer.Deny) && await answers[0] == Answer.Allow && await answers[1] == Answer.Deny);
Check("an answer counts once", !desk.Give(plain.Id, Answer.Deny));
desk.Apply(HookEvent.TryParse(Json("Stop"))!);
Check("a subagent's request outlives its session's stop", desk.Open is [{ Agent: true }]);
desk.Apply(HookEvent.TryParse(Json("Interrupt", id: "other"))!); desk.Apply(HookEvent.TryParse(Json("Interrupt"))!);
Check("Esc in the terminal lets go", await answers[2] == Answer.Terminal && desk.Open.Count == 0);
var (first1, second1) = (desk.AskAsync(plain), desk.AskAsync(Request("Bash", new { command = "ls" })!));
desk.Apply(HookEvent.TryParse(Json("PostToolUse", Ls))!);
Check("one result settles one of two equal requests", await first1 == Answer.Terminal && !second1.IsCompleted && desk.Open.Count == 1);
desk.Apply(HookEvent.TryParse(Json("SessionEnd"))!);
Check("nobody answers: the terminal decides", await desk.AskAsync(plain, TimeSpan.FromMilliseconds(30)) == Answer.Terminal && desk.Open.Count == 0);
Check("the terminal's decision is silence", HookServer.Decision(Answer.Terminal) is null);

Check("where a session is", Spot.Read("com.x.y", "Apple_Terminal", "ttys003") == new Spot(Spot.Terminal, "ttys003") && Spot.Read(null, "waveterm", "ttys003") == new Spot(Spot.Wave, null)
    && Spot.Read("com.microsoft.VSCode", "vscode", "??") == new Spot("com.microsoft.VSCode", null) && Spot.Read(Spot.Terminal, null, "x; rm") == new Spot(Spot.Terminal, null));
Check("nowhere to go", Spot.Read(null, null, "ttys003") is null && Spot.Read("-a Mail", null, null) is null && Spot.Read("", "xterm", null) is null);
var located = new SessionTracker();
located.Apply(HookEvent.TryParse(Json("UserPromptSubmit"))! with { Spot = new(Spot.Terminal, "ttys001") });
Send(located, "PostToolUse", Ls);
Check("a session keeps its place", located.SpotOf("s1") == new Spot(Spot.Terminal, "ttys001") && located.Snapshot()[0].Spot is not null && located.SpotOf("s2") is null);

var (later, busyShop) = (new Held(), new SessionTracker());
Send(busyShop, "UserPromptSubmit", id: "b");
later.Add(Send(busyShop, "Stop", id: "a")!); later.Add(Send(busyShop, "StopFailure", id: "b")!); later.Add(Send(busyShop, "StopFailure", id: "c")!); later.Add(Send(busyShop, "Stop", id: "c")!);
Send(busyShop, "UserPromptSubmit", id: "b"); Send(busyShop, "SessionEnd", id: "a");
Check("news waits, and old news is dropped", later.Take(busyShop.Snapshot()) is { SessionId: "a" } && later.Take(busyShop.Snapshot()) is { SessionId: "c", Mood: Mood.Done } && later.Take(busyShop.Snapshot()) is null);

var house = Directory.CreateTempSubdirectory("mruk-home").FullName;
foreach (var d in new[] { "git/shop/.git", "git/shop/src", "git/it's $HOME", ".ssh", "Library/x", "git/.hidden/x" }) Directory.CreateDirectory(Path.Combine(house, d));
Directory.CreateSymbolicLink(Path.Combine(house, "git/link"), Path.Combine(house, ".ssh")); Directory.CreateSymbolicLink(Path.Combine(house, "git/all"), house);
bool May(string folder) => Errands.Refusal(folder, house) is null;
Check("tasks run in projects", May(house + "/git/shop") && May(house + "/git/shop/") && May(house + "/git/it's $HOME"));
Check("tasks never run in the home folder or its settings", new[] { "", "/", "/git/..", "/.ssh", "/Library", "/Library/x", "/library", "/git/.hidden/x", "/git/link", "/git/all", "/git/all/.ssh", "/nope" }.All(p => !May(house + p)) && !May("/") && !May(Path.GetDirectoryName(house)!) && !May("git/shop"));
Check("the folder is shown before a task starts", Errands.Note(house + "/git/shop/src", house) == "Claude Code starts in ~/git/shop/src, in a Terminal window. It counts towards your Claude usage." && Errands.Note(house + "/git/it's $HOME", house).EndsWith("cannot be undone."));

var fakeTool = Path.Combine(house, "cla'ude");
File.WriteAllText(fakeTool, "#!/bin/sh\npwd > \"$0.out\"; printf '%s\\n' \"$@\" >> \"$0.out\"; echo $$ >> \"$0.out\"; sleep 30\n");
if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(fakeTool, UnixFileMode.UserRead | UnixFileMode.UserExecute);
var watchClock = new FakeClock();
var (errands, seenBy) = (new Errands(Path.Combine(house, ".mruk/tasks"), watchClock), new SessionTracker());
const string Nasty = "--dangerously-skip-permissions it's $(touch x) `y` \"z\" \\ żółw";
var command = errands.Prepare(fakeTool, house + "/git/it's $HOME", $"  {Nasty} ");
var id1 = errands.Last!.SessionId;
Check("a task is private and waits for its window", errands.IsBusy([]) && (OperatingSystem.IsWindows() || (File.GetUnixFileMode(command) & (UnixFileMode.GroupRead | UnixFileMode.OtherRead)) == 0));
using (var window = System.Diagnostics.Process.Start(command))
{
    string[] ran = [];
    for (var i = 0; i < 200 && ran.Length < 9; i++) { await Task.Delay(20); if (File.Exists(fakeTool + ".out")) ran = File.ReadAllLines(fakeTool + ".out"); }
    Check("the request reaches Claude Code as one word, in ask-first mode", ran.SequenceEqual([house + "/git/it's $HOME", "--permission-mode", "default", "--session-id", id1, "--", Nasty, $"{window.Id}"]));
    Check("the script is gone once it runs", !File.Exists(command));
    void Hear(string ev) { var e = HookEvent.TryParse(Json(ev, id: id1))!; errands.Apply(e); seenBy.Apply(e); }
    watchClock.Now += TimeSpan.FromSeconds(26);
    Check("silence is noticed once", errands.IsOddlyQuiet() && !errands.IsOddlyQuiet());
    watchClock.Now += TimeSpan.FromMinutes(5);
    var unheard = errands.IsBusy(seenBy.Snapshot());
    Hear("UserPromptSubmit");
    var working = errands.IsBusy(seenBy.Snapshot());
    Hear("Stop");
    var finished = errands.IsBusy(seenBy.Snapshot());
    Hear("UserPromptSubmit");
    var again = errands.IsBusy(seenBy.Snapshot());
    Hear("SessionEnd");
    Check("one task at a time, until it is finished", unheard && working && !finished && again && !errands.IsBusy(seenBy.Snapshot()));
    Hear("UserPromptSubmit");
    window.Kill(); window.WaitForExit();
    Check("closing the window ends the task", !errands.IsBusy(seenBy.Snapshot()));
}
errands.Prepare(fakeTool, house, "x");
watchClock.Now += TimeSpan.FromMinutes(2);
Check("a window that never opened does not block the next task", !errands.IsBusy([]));
Check("the end of a task is short", string.Join(' ', BubbleText.Report("shop is finished.", "**All fixed**\n- a\n- b\n- c\n- d").Select(l => $"{l.Kind}:{l.Text}")) == "Headline:shop is finished. Point:All fixed Point:a Point:b" && BubbleText.Report("x", null).Count == 1);

var noon = new FakeClock { Now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero) };
var usage = new UsageTracker(noon);
long InHours(double h) => noon.Now.AddHours(h).ToUnixTimeSeconds();
string Warn(string id, double? context, (double Used, long At)? five, (double Used, long At)? week = null)
{
    string Limit((double Used, long At)? w) => w is { } x ? string.Create(CultureInfo.InvariantCulture, $$"""{"used_percentage":{{x.Used}},"resets_at":{{x.At}}}""") : "null";
    return string.Join('|', usage.Apply(UsageReading.TryParse($$"""{"session_id":"{{id}}","cwd":"/x/shop","context_window":{"used_percentage":{{context?.ToString(CultureInfo.InvariantCulture) ?? "null"}} },"rate_limits":{"five_hour":{{Limit(five)}},"seven_day":{{Limit(week)}} } }""")!).Select(l => l.Text));
}
Check("usage without limits or context", UsageReading.TryParse("""{"session_id":"a","cwd":"/x/shop"}""") is { Context: null, FiveHours: null, Week: null, Project: "shop" } && UsageReading.TryParse("{}") is null && UsageReading.TryParse("x") is null);
Check("no warning while there is plenty", Warn("a", 40, (42.9, InHours(2)), (61, InHours(48))) == "" && usage.Meters() is [{ Text: "5 hours: 42%", Value: 42.9, Aside: "resets at 14:00" }, { Text: "Week: 61%", Aside: "resets Fri at 12:00" }] && usage.Context("a") == 40);
Check("warns once at 80 and once at 95", Warn("a", 40, (81, InHours(2))) == "You have used 81% of your 5-hour limit. It resets at 14:00." && Warn("a", 40, (90, InHours(2))) == "" && Warn("a", 40, (96, InHours(2))).StartsWith("You have used 96%") && Warn("a", 40, (99, InHours(2))) == "");
Check("an idle session does not bring old numbers back", Warn("b", 5, (30, InHours(2))) == "" && Warn("a", 40, (99, InHours(2))) == "" && usage.Meters()[0].Value == 30);
Check("a new window warns again", Warn("a", 40, (82, InHours(6))) != "");
Check("context warns once until it is summarised", Warn("a", 91, null) == "shop has used 91% of its context. Claude will summarise it soon." && Warn("a", 93, null) == "" && Warn("a", 12, null) == "" && Warn("a", 92, null) != "");
noon.Now = noon.Now.AddHours(7);
Check("a limit that was reset is not shown", usage.Meters() is [{ Text: "Week: 61%" }]);

var voice = new Voice(new Random(1));
var alert = new Alert(Mood.Waiting, "shop", "Bash", null);
Check("sarcasm 0 is plain", Enumerable.Range(0, 50).All(_ => voice.Say(alert, new() { Sarcasm = 0, Verbosity = 0 }) == "shop needs your approval."));
var said = Enumerable.Range(0, 50).Select(_ => voice.Say(alert, new() { Sarcasm = 100, Verbosity = 0 })).ToList();
Check("sarcasm 100 never repeats back to back", said.Zip(said.Skip(1)).All(p => p.First != p.Second) && !said.Contains("shop needs your approval."));
Check("verbosity adds the tool", voice.Say(alert, new()).EndsWith("Tool: Bash"));
Check("NeedsMe skips finished runs", !new Settings { Interruptions = Interruptions.NeedsMe }.ShouldSpeak(Mood.Done));

// Each step is the mouse at one moment: presses so far, button down, position, and whether the window has the keyboard.
bool ClickedAway(params (long Presses, bool Down, double X, double Y, bool Active)[] steps)
{
    var (away, now) = (new ClickAway(), 0.0);
    return steps.Any(s => away.Update(s.Presses, s.Down, s.X, s.Y, new Box(100, 100, 600, 100), s.Active, now += 0.03));
}
Check("a click elsewhere closes the question", ClickedAway((7, false, 0, 0, true), (8, true, 20, 20, false), (8, false, 21, 20, false)));
Check("a click too quick to see down counts", ClickedAway((7, false, 0, 0, true), (8, false, 20, 20, false)));
Check("the other app may come forward late", ClickedAway((7, false, 0, 0, true), (8, false, 20, 20, true), (8, false, 20, 20, false)));
Check("a drag elsewhere keeps the question", !ClickedAway((7, false, 0, 0, true), (8, true, 20, 20, false), (8, true, 90, 20, false), (8, false, 90, 20, false)));
Check("a drag of the question keeps it", !ClickedAway((7, false, 0, 0, true), (8, true, 150, 150, true), (8, false, 900, 900, false)));
Check("a click after a drag still closes it", ClickedAway((7, false, 0, 0, true), (8, true, 20, 20, false), (8, false, 90, 20, false), (9, true, 90, 20, false), (9, false, 90, 20, false)));
Check("a click in the question keeps it", !ClickedAway((7, false, 0, 0, false), (8, true, 150, 150, false), (8, false, 150, 150, true)));
Check("a click that leaves the keyboard here keeps it", !ClickedAway((7, false, 0, 0, true), (8, true, 20, 20, true), (8, false, 20, 20, true)));
Check("the click that opened it does not count", !ClickedAway((8, true, 20, 20, false), (8, false, 20, 20, false)));

int ClickedOut(long? ours, params (long Presses, bool Over, bool Menu)[] steps)
{
    var click = new ClickOut();
    if (ours is { } presses) click.Ours(presses);
    return steps.Count(s => click.Update(s.Presses, s.Over, s.Menu));
}
Check("a click elsewhere sends him to rest, once", ClickedOut(null, (7, true, false), (8, false, false), (8, false, false)) == 1);
Check("the click that woke him does not", ClickedOut(null, (8, false, false), (8, false, false)) == 0);
Check("a click on him or a bubble does not", ClickedOut(null, (7, false, false), (8, true, false), (8, false, false)) == 0);
Check("a click on a bubble that moved away does not", ClickedOut(8, (7, true, false), (8, false, false)) == 0);
Check("the next click elsewhere still does", ClickedOut(8, (7, true, false), (8, false, false), (9, false, false)) == 1);
Check("a click in his menu does not", ClickedOut(null, (7, false, true), (8, false, true), (8, false, false)) == 0);
Check("a click that closes his menu does not", ClickedOut(null, (7, false, true), (8, false, false)) == 0);
Check("a click after the menu does", ClickedOut(null, (7, false, true), (8, false, false), (9, false, false)) == 1);

string[] Play(SkinPlayer k, Mood m, double seconds, bool open = false)
{
    var seen = new List<string>();
    for (var i = 0; i < seconds * 60; i++) { k.Advance(1 / 60.0, m, open); if (seen.LastOrDefault() != k.Frame) seen.Add(k.Frame); }
    return [.. seen];
}
string[] Names(string[] frames) => [.. frames.Select(f => f.Split('-')[0]).Aggregate(new List<string>(), (l, n) => { if (l.LastOrDefault() != n) l.Add(n); return l; })];
var chestnut = new SkinPlayer(new Random(1));
Check("Kasztan starts closed and peeks", Names(Play(chestnut, Mood.Idle, 12)) is ["idle", "peek", "idle", ..]);
var unfolding = Play(chestnut, Mood.Working, 8);
Check("idle -> unfold -> work", Names(unfolding)[^3..] is ["unfold", "work_in", "work"] && unfolding.Contains("unfold-00") && unfolding.Contains("unfold-25"));
Check("work -> wait goes through standing", Names(Play(chestnut, Mood.Waiting, 6)) is ["work", "work_in", "wait_in", "wait"]);
var folding = Play(chestnut, Mood.Idle, 5);
Check("folds back up in reverse", Array.IndexOf(folding, "unfold-25") is >= 0 and var first && first < Array.IndexOf(folding, "unfold-00") && folding[^1].StartsWith("idle"));
var react = new SkinPlayer(); react.Advance(0.05, Mood.Idle);
Check("reacts within 3 seconds", Play(react, Mood.Waiting, 3)[^1].StartsWith("wait-"));
react.Advance(100_000, Mood.Waiting);
Check("survives sleep", react.Frame.StartsWith("wait-"));

var poked = new SkinPlayer(new Random(1)); Play(poked, Mood.Idle, 0.3);
Check("a poke opens him within 1.3 seconds", Play(poked, Mood.Idle, 1.3, open: true)[^1] == "unfold-25");
Check("he stays open", Play(poked, Mood.Idle, 5, open: true) is ["unfold-25"]);
Check("work starts from open", Names(Play(poked, Mood.Working, 3, open: true)) is ["work_in", "work"] or ["unfold", "work_in", "work"]);
Check("and returns to open", Names(Play(poked, Mood.Idle, 3, open: true)) is ["work", "work_in", "unfold"]);
Check("then he folds up", Names(Play(poked, Mood.Idle, 3)) is ["unfold", "idle"] && poked.Frame.StartsWith("idle"));
Play(poked, Mood.Idle, 0.6, open: true);
Check("closing halfway still ends closed", Play(poked, Mood.Idle, 4)[^1] is var end && (end.StartsWith("idle") || end.StartsWith("peek")));

List<Trick> Tricks(bool busy, bool city)
{
    var (list, dice) = (new List<Trick>(), new Random(1));
    for (var i = 0; i < 200; i++) list.Add(QuickTasks.Surprise(list.Count > 0 ? list[^1] : null, busy, city, dice));
    return list;
}
Check("the arrow never repeats itself", new[] { true, false }.All(b => Tricks(b, true) is var l && l.Zip(l.Skip(1)).All(p => p.First != p.Second)));
Check("the arrow shows everything", Tricks(false, true).Distinct().Count() == 4);
Check("no weather without a city", !Tricks(false, false).Contains(Trick.Weather));
Check("only instant tricks while busy", Tricks(true, true).Distinct().Order() is var quick && quick.SequenceEqual([Trick.Clock, Trick.Decision]));

var newest = new Newest();
var macTask = newest.Start(Trick.Computer);
Check("a second click on the same task changes nothing", macTask is not null && newest.Start(Trick.Computer) is null);
var skyTask = newest.Start(Trick.Weather);
Check("a late answer to an older task is dropped", !newest.Finish(macTask!.Value) && newest.Trick == Trick.Weather && newest.Finish(skyTask!.Value) && newest.Trick is null);
var droppedTask = newest.Start(Trick.Computer); newest.Cancel();
var askedAgain = newest.Start(Trick.Computer);
Check("a dropped answer stays dropped when he is asked again", !newest.Finish(droppedTask!.Value) && newest.Finish(askedAgain!.Value) && !newest.Finish(askedAgain.Value));

List<Sound> Stirs(SkinPlayer k, Mood m, double seconds, bool open = false)
{
    var heard = new List<Sound>();
    for (var i = 0; i < seconds * 60; i++) { k.Advance(1 / 60.0, m, open); if (k.Stirred is { } s) heard.Add(s); }
    return heard;
}
var stirring = new SkinPlayer(new Random(1));
Check("a peek is reported once", Stirs(stirring, Mood.Idle, 8) is [Sound.Peek]);
Check("opening up for work is reported once", Stirs(stirring, Mood.Working, 6) is [Sound.Wake]);
Check("changing between states is quiet", Stirs(stirring, Mood.Waiting, 6).Count == 0 && Stirs(stirring, Mood.Idle, 3).Count == 0);
Check("a poke is not his own idea", Stirs(new SkinPlayer(), Mood.Idle, 3, open: true).Count == 0);

Check("every sound is audible, short and never too loud", AllSounds().All(x => Sounds.Samples(x.Item1, x.Item2) is var d
    && Math.Abs(d.Max(Math.Abs) - Sounds.Loudness(x.Item1)) < 0.001 && d.Length < 4 * Sounds.Rate && Math.Abs(d[0]) < 0.01 && Math.Abs(d[^1]) < 0.01));
Check("sounds never change", AllSounds().All(x => Sounds.Wav(x.Item1, x.Item2).AsSpan().SequenceEqual(Sounds.Wav(x.Item1, x.Item2))));
Check("a poke sounds different for everyone", Enum.GetValues<Skin>().Select(k => Convert.ToHexString(Sounds.Wav(Sound.Poke, k))).Distinct().Count() == Enum.GetValues<Skin>().Length);

Check("everyone talks for a moment, softly", AllPhrases().All(x => Babble.Samples(x.Item1, x.Item2, x.Item3) is var d
    && Math.Abs(d.Max(Math.Abs) - Babble.Loudness) < 0.001 && d.Length > 0.8 * Sounds.Rate && d.Length < 3.5 * Sounds.Rate && Math.Abs(d[0]) < 0.01 && Math.Abs(d[^1]) < 0.01));
Check("nobody says the same", AllPhrases().Select(x => Convert.ToHexString(Sounds.Wav(Babble.Samples(x.Item1, x.Item2, x.Item3)))).Distinct().Count() == AllPhrases().Count());
Check("he moves with his voice", AllPhrases().All(x => Babble.Movement(Babble.Samples(x.Item1, x.Item2, x.Item3)) is var m && m.Max() == 1 && m.Min() is >= 0 and < 0.2));
Check("no phrase twice in a row, also after changing the voice", new[] { Speech.Voice1, Speech.Synth1, Speech.Synth2 }.All(v => Enumerable.Range(0, 200).All(i =>
    Babble.Next(v, i % 5, new Random(i)) is var n && n != i % 5 && n >= 0 && n < Babble.Phrases(v))));
Check("talking is only for all sounds", Babble.MayTalk(Speech.Voice1, SoundLevel.All) && Babble.MayTalk(Speech.Synth1, SoundLevel.All) && Babble.MayTalk(Speech.Synth2, SoundLevel.All)
    && !Babble.MayTalk(Speech.Synth1, SoundLevel.Alerts) && !Babble.MayTalk(Speech.Synth1, SoundLevel.Off));
Check("the voice can be off by itself", !Babble.MayTalk(Speech.Off, SoundLevel.All) && Sounds.MayPlay(Sound.Poke, SoundLevel.All));
Check("a new user gets the first voice", new Settings() is { Speech: Speech.Voice1 });

Check("alerts only means alerts only", Enum.GetValues<Sound>().Where(s => Sounds.MayPlay(s, SoundLevel.Alerts)) is var few && few.SequenceEqual([Sound.Waiting, Sound.Failed, Sound.Done]));
Check("off is silent, all is not", Enum.GetValues<Sound>().All(s => Sounds.MayPlay(s, SoundLevel.All) && !Sounds.MayPlay(s, SoundLevel.Off)));
Check("every alert has a sound", Sounds.For(Mood.Waiting) == Sound.Waiting && Sounds.For(Mood.Failed) == Sound.Failed && Sounds.For(Mood.Done) == Sound.Done && Sounds.For(Mood.Working) is null);
TimeSpan At(double seconds) => TimeSpan.FromSeconds(seconds);
var recall = new Recall();
Check("no call without a request", !recall.IsDue(At(500), true));
recall.Called(At(0));
Check("calls once more after a minute", !recall.IsDue(At(59), true) && recall.IsDue(At(60), true) && !recall.IsDue(At(61), true) && !recall.IsDue(At(500), true));
recall.Called(At(0)); recall.Answered();
Check("a click stops the second call", !recall.IsDue(At(60), true));
recall.Called(At(0)); recall.IsDue(At(30), false);
Check("so does an answer in Claude Code", !recall.IsDue(At(60), true));

var frames = Path.Combine(RepositoryRoot(), "src", "Mruk.App", "Frames");
foreach (var skin in Enum.GetValues<Skin>())
    Check($"every picture of {skin} exists", SkinPlayer.Clips.All(c => Enumerable.Range(0, c.Value).All(i => File.Exists(Path.Combine(frames, Skins.Picture(skin, $"{c.Key}-{i:00}"))))));
Check("every name spells its meaning", Enum.GetValues<Skin>().All(k => string.Concat(Skins.Meaning(k).Split(' ', '-').Where(p => char.IsUpper(p[0])).Select(p => p[0])) == k.ToString().ToUpperInvariant()));

var area = new Box(0, 25, 1440, 800);
Box Bot(double x, double y) => new(x, y, 144, 163);
DesktopWindow back = new(1, new(300, 400, 600, 300)), front = new(2, new(500, 200, 600, 400));
Check("screen top edge", Snapping.Snap(Bot(600, 40), area, [], 28) == (600, 25, null));
Check("screen corner", Snapping.Snap(Bot(1290, 655), area, [], 28) == (1296, 662, null));
Check("no pull from far away", Snapping.Snap(Bot(600, 300), area, [], 28) == (600, 300, null));
Check("never leaves the screen", Snapping.Snap(Bot(-90, -200), area, [], 28) == (0, 25, null));
Check("sits on a window", Snapping.Snap(Bot(320, 250), area, [back], 28) == (320, 237, new Attachment(1, Side.Top, 20)));
Check("clings to the right side", Snapping.Snap(Bot(910, 500), area, [back], 28) == (900, 500, new Attachment(1, Side.Right, 100)));
Check("hidden edges are ignored", Snapping.Snap(Bot(560, 250), area, [front, back], 28).Attachment is null);
Check("no room above a maximised window", Snapping.Snap(Bot(600, 30), area, [new(3, area)], 28) == (600, 25, null));
Check("follows a moved window", Snapping.Follow(Bot(320, 237), new(1, Side.Top, 20), new(350, 450, 600, 300), area) == (370, 287));
Check("follows a shrunk window", Snapping.Follow(Bot(800, 237), new(1, Side.Top, 500), new(300, 400, 200, 300), area) == (428, 237));
Check("question window: bottom middle", Snapping.BottomMiddle(600, 100, 56, 4, Bot(0, 600), area) == new Box(420, 669, 600, 100));
Check("question window: moves above him", Snapping.BottomMiddle(600, 100, 56, 4, Bot(650, 662), area) == new Box(420, 558, 600, 100));
string Spots(double x, double y) => string.Join(" ", Snapping.Around(Bot(x, y), 40, 16, 4, area).Select(b => $"{b.X},{b.Y}"));
Check("quick tasks: two on each side", Spots(600, 300) == "556,333.5 556,389.5 748,333.5 748,389.5");
Check("quick tasks: all on the left at the right edge", Spots(1296, 300) == "1252,333.5 1252,389.5 1196,333.5 1196,389.5");
Check("quick tasks: all on the right at the left edge", Spots(0, 300) == "204,333.5 204,389.5 148,333.5 148,389.5");
Check("quick tasks: inside his own height, clear of the bubble", Enum.GetValues<Skin>().All(k => Skins.Visible(k) is var v
    && Snapping.Around(v, 40, 16, 4, area).All(b => b.Y >= v.Y && b.Bottom <= v.Bottom)));
Check("double size: his bubbles still fit beside him", Enum.GetValues<Skin>().All(k => Skins.Visible(k) is var v && new Box(500, 300, v.W * 2, v.H * 2) is var big
    && Snapping.Around(big, 40, 16, 4, area).All(b => b.Y >= big.Y && b.Bottom <= big.Bottom && (b.Right <= big.X || b.X >= big.Right))));
var small = Bot(600, 300);
Check("resize: feet and middle stay", Snapping.Resize(small, small.W * 2, small.H * 2, area) is var grown && grown.Bottom == small.Bottom && grown.CenterX == small.CenterX);
Check("resize: and back again", Snapping.Resize(grown, small.W, small.H, area) == small);
var corner = Bot(area.Right - small.W, area.Bottom - small.H);
Check("resize: stays in the corner, both ways", Snapping.Resize(corner, small.W * 2, small.H * 2, area) is var bigCorner
    && bigCorner.Right == area.Right && bigCorner.Bottom == area.Bottom && Snapping.Resize(bigCorner, small.W, small.H, area) == corner);
Check("resize: stays at the top left", Snapping.Resize(Bot(area.X, area.Y), small.W * 2, small.H * 2, area) == new Box(area.X, area.Y, small.W * 2, small.H * 2));
Check("resize: never off the screen", Snapping.Resize(Bot(area.X + 5, area.Y + 5), small.W * 2, small.H * 2, area) is { } kept && kept.X >= area.X && kept.Y >= area.Y);
Check("following stays on screen", Snapping.Follow(Bot(320, 237), new(1, Side.Top, 20), new(300, 60, 600, 300), area) == (320, 25));

string Shape(string text) => string.Join(" ", BubbleText.Answer(text).Select(l => l.Kind));
Check("answer: headline, points, command", Shape("**Build failed**\n- Missing `foo`\n1. Run this:\n`dotnet restore`\nBye.") == "Headline Point Point Code Text");
Check("answer: a paragraph is cut into sentences", Shape("It broke. The file a.cs is missing! Run it again.") == "Headline Point Point");
Check("answer: file names and versions stay whole", BubbleText.Answer("Update Mruk.App to 12.2.2 now.").Count == 1);
Check("answer: long answers are cut", BubbleText.Answer(string.Join('\n', Enumerable.Repeat(new string('x', 500), 20))) is { Count: 8 } cut && cut.All(l => l.Text.Length <= 220) && cut[^1].Kind == LineKind.Hint);
Check("inline code is separated", new BubbleLine(LineKind.Point, "Run `a b` now").Parts().SequenceEqual([("Run ", false), ("a b", true), (" now", false)]));

string All(IReadOnlyList<BubbleLine> lines) => string.Join("|", lines.Select(l => l.Text));
Check("clock", All(QuickTasks.Clock(new(2026, 12, 22, 23, 57, 0))) == "23:57|Tuesday, 22 December 2026|Week 52, 9 days left this year" && All(QuickTasks.Clock(new(2026, 12, 31))).EndsWith("last day of the year"));
var mac = All(QuickTasks.Computer("CPU usage: 50.0% user, 40.0% sys, 10.0% idle\nCPU usage: 9.52% user, 5.1% sys, 85.38% idle", "System-wide memory free percentage: 63%",
    " 84.2 Google Chrome Helper\n  3.0 x", "Now drawing from 'Battery Power'\n -InternalBattery-0 (id=1)\t81%; discharging; 4:10 remaining", 64L << 30, 512_000_000_000, 994_000_000_000, new(3, 4, 5, 0)));
Check("computer", mac == "All calm in here.|CPU: 15%, most by Google Chrome Helper|Memory: 37% of 64 GB in use|Disk: 512 GB free of 994 GB|Battery: 81%, discharging|Running for 3 d 4 h");
Check("computer without battery or numbers", All(QuickTasks.Computer("", "", "", "Now drawing from 'AC Power'", 0, 1, 1, TimeSpan.FromHours(2))) == "All calm in here.|Disk: 0 GB free of 0 GB|Running for 2 h 0 min");
var place = QuickTasks.ReadPlace((JsonObject)JsonNode.Parse("""{"results":[{"name":"Gdańsk","country":"Poland","latitude":54.35205,"longitude":18.64637}]}""")!)!;
Check("place", place.Name == "Gdańsk, Poland" && QuickTasks.ReadPlace([]) is null && QuickTasks.WeatherUrl(place).Contains("latitude=54.352&longitude=18.646&"));
var weather = All(QuickTasks.Weather(place, (JsonObject)JsonNode.Parse("""{"current":{"temperature_2m":-0.4,"apparent_temperature":-4.6,"weather_code":71,"wind_speed_10m":14.6},"daily":{"weather_code":[73,3],"temperature_2m_max":[1.2,3.6],"temperature_2m_min":[-3.4,0.2],"precipitation_probability_max":[80,null]}}""")!));
Check("weather", weather.StartsWith("0°C, light snow|Gdańsk, Poland, feels like -5°, wind 15 km/h|Today: -3° to 1°, snow, 80% chance of rain or snow|Tomorrow: 0° to 4°, overcast, 0%"));
var bell = new FakeClock();
var reminders = new Reminders(bell);
reminders.Add(TimeSpan.FromMinutes(10), "tea"); reminders.Add(TimeSpan.FromMinutes(5), " ");
var early = reminders.TakeDue().Count;
bell.Now += TimeSpan.FromMinutes(11);
Check("reminders ring once, in order", early == 0 && reminders.TakeDue().SequenceEqual(["Your 5 minutes are up.", "tea"]) && reminders.TakeDue().Count == 0);

var tmp = Directory.CreateTempSubdirectory("mruk").FullName;
var sp = Path.Combine(tmp, "s.json");
new Settings { Sarcasm = 7, DoubleSize = true, Sounds = SoundLevel.Alerts, Speech = Speech.Synth2, X = 5, City = place, TaskFolders = ["/a/b"] }.Save(sp);
File.WriteAllText(sp + "2", """{"Skin":"Gone","Sarcasm":7}""");
Check("unknown skin keeps other settings", Settings.Load(sp + "2") is { Skin: Skin.Kasztan, Sarcasm: 7, Sounds: SoundLevel.All });
File.WriteAllText(sp + "3", """{"Skin":"Mruk","Sarcasm":7}""");
Check("the old MRUK skin becomes Ognik", Settings.Load(sp + "3") is { Skin: Skin.Ognik, Sarcasm: 7, DoubleSize: false });
File.WriteAllText(sp + "4", """{"Sounds":false,"Sarcasm":7}"""); File.WriteAllText(sp + "5", """{"Sounds":true,"Sarcasm":7}""");
Check("the old on and off still work", Settings.Load(sp + "4") is { Sounds: SoundLevel.Off, Sarcasm: 7 } && Settings.Load(sp + "5") is { Sounds: SoundLevel.All, Sarcasm: 7 });
Check("settings round trip", Settings.Load(sp) is { Sarcasm: 7, DoubleSize: true, Sounds: SoundLevel.Alerts, Speech: Speech.Synth2, X: 5, City.Latitude: 54.35205, TaskFolders: ["/a/b"] } && Settings.Load(sp + "x") == new Settings());

var cp = Path.Combine(tmp, ".claude", "settings.json");
Directory.CreateDirectory(Path.GetDirectoryName(cp)!);
var original = """{"model":"opus","hooks":{"Stop":[{"hooks":[{"type":"command","command":"say done"}]}],"PreToolUse":[]}}""";
File.WriteAllText(cp, original);
HookInstaller.Install(47816, cp); HookInstaller.Install(47999, cp);
var hooks = JsonNode.Parse(File.ReadAllText(cp))!["hooks"]!;
Check("the request hook waits, the others do not", (int)hooks["PermissionRequest"]![0]!["hooks"]![0]!["timeout"]! == 600 && ((string)hooks["PermissionRequest"]![0]!["hooks"]![0]!["command"]!).Contains("/ask") && (int)hooks["Stop"]![1]!["hooks"]![0]!["timeout"]! == 2);
Check("install twice keeps one entry and the user's hook", hooks["Stop"]!.AsArray().Count == 2 && hooks["Interrupt"]!.AsArray().Count == 1 && File.ReadAllText(cp).Contains("47999") && !File.ReadAllText(cp).Contains("47816"));
HookInstaller.Uninstall(cp);
Check("uninstall restores the original", JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(cp)), JsonNode.Parse(original)));
Check("the added status line prints nothing and goes away again", original.Contains("statusLine") == false && !File.ReadAllText(cp).Contains("statusLine"));
var ownLine = "input=$(cat)\n# mine; }\nprintf '%s\\n' \"[$input] 100%\"; exit 3";
var withLine = new JsonObject { ["statusLine"] = new JsonObject { ["type"] = "command", ["command"] = ownLine, ["padding"] = 2 } }.ToJsonString();
File.WriteAllText(cp, withLine);
HookInstaller.Install(47999, cp); HookInstaller.Install(47899, cp);
var wrapped = JsonNode.Parse(File.ReadAllText(cp))!["statusLine"]!;
HookInstaller.Uninstall(cp);
Check("the user's status line comes back exactly", (int)wrapped["padding"]! == 2 && JsonNode.DeepEquals(JsonNode.Parse(File.ReadAllText(cp)), JsonNode.Parse(withLine)));
File.WriteAllText(cp, "{ // broken");
try { HookInstaller.Install(1, cp); } catch (System.Text.Json.JsonException) { }
Check("invalid settings are left untouched", File.ReadAllText(cp) == "{ // broken");

const int port = 47899;
var got = new List<HookEvent>();
var readings = new List<UsageReading>();
using (var server = new HookServer(port, got.Add, desk, readings.Add))
{
    server.Start();
    int Curl(string body)
    {
        var p = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("/bin/sh", ["-c", HookInstaller.Command(port)]) { RedirectStandardInput = true })!;
        p.StandardInput.Write(body); p.StandardInput.Close(); p.WaitForExit(); return p.ExitCode;
    }
    Check("the installed command delivers", Curl(Json("Stop", ""","last_assistant_message":"Zażółć" """)) == 0 && got is [{ Name: "Stop", Message: "Zażółć" }]);
    Curl(Json("PostToolUse", $$""","tool_response":"{{new string('x', 3_000_000)}}" """));
    Check("3 MB payload delivers", got.Count == 2);
    (string Out, int Exit) Sh(string command, string body)
    {
        var start = new System.Diagnostics.ProcessStartInfo("/bin/sh", ["-c", command]) { RedirectStandardInput = true, RedirectStandardOutput = true };
        start.Environment["TERM_PROGRAM"] = "waveterm";
        (start.Environment["__CFBundleIdentifier"], start.Environment["CLAUDE_CODE_ENTRYPOINT"]) = ("com.apple.Terminal", "cli");
        var p = System.Diagnostics.Process.Start(start)!;
        p.StandardInput.Write(body); p.StandardInput.Close();
        var text = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return (text, p.ExitCode);
    }
    async Task<Approval> Asked(int count = 1)
    {
        for (var i = 0; i < 300 && desk.Open.Count < count; i++) await Task.Delay(10);
        return desk.Open[^1];
    }
    var asking = Task.Run(() => Sh(HookInstaller.AskCommand(port), Json("PermissionRequest", Ls)));
    var open = await Asked();
    Check("other events pass while a request waits", Curl(Json("UserPromptSubmit", id: "s9")) == 0 && got[^1].SessionId == "s9" && !asking.IsCompleted && got.First(e => e.Name == "PermissionRequest").Spot is { App: Spot.Wave });
    desk.Give(open.Id, Answer.Allow);
    var said1 = JsonNode.Parse((await asking).Out)!["hookSpecificOutput"]!;
    Check("allow is printed for Claude Code", (string)said1["hookEventName"]! == "PermissionRequest" && (string)said1["decision"]!["behavior"]! == "allow");
    asking = Task.Run(() => Sh(HookInstaller.AskCommand(port), Json("PermissionRequest", Rm)));
    desk.Give((await Asked()).Id, Answer.Deny);
    Check("deny is printed for Claude Code", (string)JsonNode.Parse((await asking).Out)!["hookSpecificOutput"]!["decision"]!["behavior"]! == "deny");
    asking = Task.Run(() => Sh(HookInstaller.AskCommand(port), Json("PermissionRequest", Rm)));
    desk.Give((await Asked()).Id, Answer.Terminal);
    Check("open terminal prints nothing", await asking == ("", 0));
    const string Used = """{"session_id":"s1","cwd":"/x/żaba","rate_limits":{"five_hour":{"used_percentage":5,"resets_at":99}},"text":"it's 100% \\n $HOME"}""";
    var shown = Sh((string)wrapped["command"]!, Used);
    for (var i = 0; i < 100 && readings.Count == 0; i++) await Task.Delay(10);
    Check("the user's status line still gets its data", shown == ($"[{Used}] 100%\n", 3) && readings is [{ Project: "żaba" }]);
    Check("the added status line prints nothing", Sh(HookInstaller.StatusCommand(port, null), Used) == ("", 0));
    asking = Task.Run(() => Sh(HookInstaller.AskCommand(port), Json("PermissionRequest", Rm)));
    await Asked();
    using var http = new HttpClient();
    var before = got.Count;
    var r = await http.PostAsync($"http://127.0.0.1:{port}/hook", new StringContent(Json("Stop")));
    Check("missing header is refused", r.StatusCode == HttpStatusCode.Forbidden && got.Count == before);
    server.Dispose();
    Check("quitting while a request waits leaves it to the terminal", await asking == ("", 0));
    Check("app closed: command still exits 0", Curl(Json("Stop")) == 0 && Sh(HookInstaller.AskCommand(port), Json("PermissionRequest", Ls)) == ("", 0));
}

Check("window capture arguments", string.Join(' ', Screenshot.WindowArguments(42, "/t/a.png")) == "-x -o -l 42 /t/a.png");
Check("screen capture arguments", string.Join(' ', Screenshot.ScreenArguments(new(-1440, 0, 1440, 900), "/t/a.png")) == "-x -R -1440,0,1440,900 /t/a.png");
var png = Path.Combine(tmp, "a.png");
File.WriteAllBytes(png, [0x89, 0x50, 0x4E, 0x47, 13, 10, 26, 10, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, 0, 0, 7, 0xD0, 0, 0, 4, 0]);
Check("selection arguments", string.Join(' ', Screenshot.SelectionArguments("/t/a.png")) == "-x -i -s /t/a.png");
var time = new FakeClock();
var eyes = new FakeEyes();
var talk = new Conversation([7], Eyes.Local, () => eyes, time);
for (var i = 0; i < 9; i++) await talk.AskAsync($"q{i}");
Check("conversation remembers the last six", eyes.Earlier.Count == 6 && eyes.Earlier[^1] == new Turn("q7", "a"));
time.Now += TimeSpan.FromMinutes(14);
var fresh = !talk.Expired;
time.Now += TimeSpan.FromMinutes(2);
Check("picture is forgotten after 15 minutes", fresh && talk.Expired);
Check("PNG size", await Screenshot.LongestSideAsync(png) == 2000);

async Task<string> Fails(Func<Task> action)
{
    try { await action(); return "no error"; } catch (VisionException e) { return e.Message; }
}
Check("remote Ollama is refused", (await Fails(() => Task.FromResult(new VisionClient("http://example.com:11434", null)))).Contains("this computer"));
const string ollama = "http://127.0.0.1:47898";
using (var vision = new VisionClient(ollama, null))
    Check("Ollama not running", (await Fails(() => vision.AskAsync([1], [], null))).Contains("not running"));


var fakeClaude = Path.Combine(tmp, "claude");
async Task<string> AskClaude(string script, params Turn[] earlier)
{
    File.WriteAllText(fakeClaude, "#!/bin/sh\n" + script);
    if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(fakeClaude, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
    using IVision claude = new ClaudeVision(fakeClaude, "sonnet");
    return await claude.AskAsync([1, 2, 3], earlier, "co tu jest źle?");
}
var reply = await AskClaude($$"""
    cat > "{{tmp}}/in"; printf '%s\n' "$@" > "{{tmp}}/args"
    echo '{"type":"system"}'; echo '{"type":"result","is_error":false,"result":" Żółty błąd. "}'
    """);
var sent = JsonNode.Parse(File.ReadAllText(Path.Combine(tmp, "in")))!["message"]!["content"]!;
var given = File.ReadAllLines(Path.Combine(tmp, "args"));
Check("Claude answers", reply == "Żółty błąd.");
Check("Claude gets the picture and question", (string?)sent[0]!["source"]!["data"] == "AQID" && (string?)sent[1]!["text"] == "co tu jest źle?");
Check("Claude gets no tools and no hooks", given[Array.IndexOf(given, "--tools") + 1] == "" && given.Contains("""{"disableAllHooks":true}""") && given.Contains("--no-session-persistence") && given[^1] == "sonnet");
await AskClaude($$"""cat > "{{tmp}}/in"; echo '{"type":"result","result":"ok"}'""", new Turn("first?", "A cat."));
var told = (string?)JsonNode.Parse(File.ReadAllText(Path.Combine(tmp, "in")))!["message"]!["content"]![1]!["text"];
Check("Claude is told the earlier turns", told!.Contains("first?") && told.Contains("A cat.") && told.EndsWith("co tu jest źle?"));
Check("signed out gives a hint", (await Fails(() => AskClaude("""cat >/dev/null; echo '{"type":"result","is_error":true,"result":"Not logged in. Please run /login"}'; exit 1"""))).Contains("not signed in"));
Check("early exit shows the reason", (await Fails(() => AskClaude("echo 'unknown option' >&2; exit 1"))).Contains("unknown option"));
foreach (var v in new[] { "v9.11.2", "v22.17.0", "v24.1.0" }) Directory.CreateDirectory(Path.Combine(tmp, ".nvm/versions/node", v, "bin"));
foreach (var v in new[] { "v9.11.2", "v22.17.0" }) File.WriteAllText(Path.Combine(tmp, ".nvm/versions/node", v, "bin/claude"), "");
Check("finds Claude Code installed with nvm", ClaudeVision.FindInNvm(tmp)?.EndsWith("v22.17.0/bin/claude") == true && ClaudeVision.FindInNvm("/nope") is null);
Check("missing Claude Code gives a hint", (await Fails(() => new ClaudeVision("/nope/claude", null).AskAsync([1], [], null))).Contains("ClaudePath"));

JsonNode? asked = null;
var models = """{"models":[{"name":"eyes-cloud","size":900000000,"modified_at":"2026-12-04"},{"name":"remote","size":400,"modified_at":"2026-12-03"},{"name":"text","size":900000000,"modified_at":"2026-12-02"},{"name":"eyes:8b","size":900000000,"modified_at":"2026-12-01"}]}""";
using (var fake = new HttpListener())
{
    fake.Prefixes.Add(ollama + "/");
    fake.Start();
    _ = Task.Run(async () =>
    {
        while (true)
        {
            var c = await fake.GetContextAsync();
            var body = await new StreamReader(c.Request.InputStream).ReadToEndAsync();
            var reply = c.Request.Url!.AbsolutePath switch
            {
                "/api/tags" => models,
                "/api/show" => body.Contains("eyes") ? """{"capabilities":["completion","vision"]}""" : """{"capabilities":["completion"]}""",
                _ => """{"message":{"content":" A red error. "}}""",
            };
            if (c.Request.Url.AbsolutePath == "/api/chat") asked = JsonNode.Parse(body);
            c.Response.Close(Encoding.UTF8.GetBytes(reply), false);
        }
    });
    using (var vision = new VisionClient(ollama, null))
        Check("picks a local model that can see", await vision.AskAsync([1, 2, 3], [], " why red? ") == "A red error." && (string?)asked!["model"] == "eyes:8b");
    Check("sends the picture and question", (string?)asked!["messages"]![1]!["images"]![0] == "AQID" && (string?)asked["messages"]![1]!["content"] == "why red?" && (bool)asked["stream"]! == false);
    using (var vision = new VisionClient(ollama, null)) await vision.AskAsync([1, 2, 3], [new("first?", "A cat.")], "and now?");
    var thread = asked!["messages"]!.AsArray();
    Check("local model gets the earlier turns", thread.Select(m => (string?)m!["role"]).SequenceEqual(["system", "user", "assistant", "user"]) && thread[1]!["images"] is not null && thread[3]!["images"] is null && (string?)thread[3]!["content"] == "and now?");
    using (var vision = new VisionClient(ollama, "eyes-cloud"))
        Check("cloud model is refused even when chosen", (await Fails(() => vision.AskAsync([1], [], null))).Contains("local model"));
    models = """{"models":[]}""";
    using (var vision = new VisionClient(ollama, null))
        Check("no model gives a hint", (await Fails(() => vision.AskAsync([1], [], null))).Contains("ollama pull"));
}

Console.WriteLine(failed == 0 ? "\nAll checks passed." : $"\n{failed} failed.");
return failed;

static string RepositoryRoot()
{
    var dir = new DirectoryInfo(AppContext.BaseDirectory);
    while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Mruk.slnx"))) dir = dir.Parent;
    return dir?.FullName ?? throw new DirectoryNotFoundException("Mruk.slnx was not found above the build folder.");
}

sealed class FakeClock : TimeProvider
{
    public DateTimeOffset Now = DateTimeOffset.UnixEpoch;
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class FakeEyes : IVision
{
    public IReadOnlyList<Turn> Earlier = [];
    public Task<string> AskAsync(byte[] image, IReadOnlyList<Turn> earlier, string? question, CancellationToken cancel = default)
    {
        Earlier = [.. earlier];
        return Task.FromResult("a");
    }
    public void Dispose() { }
}
