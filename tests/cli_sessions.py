"""Black-box checks. Run after dotnet build -c Release from the repository root."""
import pathlib, subprocess, tempfile, json

root = pathlib.Path.cwd()
dll = pathlib.Path("src/Transport.CLI/bin/Release/net11.0/Transport.CLI.dll").resolve()

def run(*args, stdin="", fail=False):
    p = subprocess.run(["dotnet", str(dll), *args], input=stdin, text=True, capture_output=True, cwd=folder)
    assert p.returncode == (2 if fail else 0), (args, p.returncode, p.stdout, p.stderr)
    return p.stderr if fail else p.stdout

with tempfile.TemporaryDirectory() as tmp:
    folder = pathlib.Path(tmp)
    session = ("--session", "working.json")
    queries = (("world", "status"), ("track", "list"), ("signal", "list"), ("block", "list"),
               ("route", "find", "0", "0", "600", "0"), ("map", "render", "300", "0", "640"))

    # The examples must stay runnable and show what they describe.
    loop = run("--script", str(root/"examples/passing-loop.rail"))
    assert "signals=0 blocks=1" in loop and "signals=4 blocks=4" in loop and "length_m=600.000 legs=5" in loop
    turning = run("--script", str(root/"examples/turning-loop.rail"))
    assert "block=2" in turning and "from_m=120.000 to_m=60.000" in turning and "to_m=10.000" in turning
    print("PASS examples of a passing loop and a turning loop")

    # A new process continues from the saved railway at a nonzero tick.
    script = (root/"examples/passing-loop.rail").read_text() + 'simulation run 360\nworld save "copy one.json"\n'
    live = run(*session, "--script", "-", stdin=script)
    run(*session, "signal", "remove", "200", "0")
    assert "signals=3 blocks=3" in run(*session, "world", "status")
    run(*session, "world", "load", "copy one.json")
    for query in queries:
        observed = run(*session, *query)
        assert observed == run("--session", "copy one.json", *query)
        assert query[0] not in ("block", "route") or observed in live, query
    assert "tick=360" in run(*session, "world", "status")
    assert json.loads((folder/"working.json").read_text())["Version"] == 6
    print("PASS save, load and queries across processes")

    # Refused commands explain themselves and change nothing.
    before = (folder/"working.json").read_bytes()
    for command, reason in (("track build 0 0 0 0", "Minimum length"), ("track build 300 40 300 -40", "overlap"),
                            ("track build 500 0 520 30", "Minimum radius"), ("track build 200 0 240 -20", "Remove the signal"),
                            ("track build 1 2 3", "Unknown command"), ("track build a b c d", ""),
                            ("signal add 200 0", "already a signal"), ("signal add 150 0", "beside the junction"),
                            ("signal add 100 50", "No track"), ("signal add 100 0 --towards 100 50", "ahead or behind"),
                            ("signal remove 50 0", "No signal"), ("signal turn 50 0", "No signal"), ("route find 0 0 0 90", "destination"),
                            ("route find 100 0 50 0 --towards 600 0", "without reversing"),
                            ("simulation run -1", "ticks"), (f"simulation run {2**63 - 1}", "ticks"),
                            # Tools of the former model are gone.
                            ("track loop 0 2", "Unknown command"), ("track turnout 0 0 40 20", "Unknown command"),
                            ("train add", "Unknown command"), ("route list", "Unknown command")):
        error = run(*session, *command.split(), fail=True)
        assert error.strip() and reason in error, (command, error)
    run(*session, "--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert "line 2" in run("--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert before == (folder/"working.json").read_bytes()
    print("PASS refused commands and failed scripts leave the save unchanged")

    preview = run(*session, "track", "preview", "600", "0", "700", "30")
    assert "valid=True" in preview and "joins_start=track1@600.000" in preview and "joins_end=none" in preview
    assert "valid=False" in run(*session, "track", "preview", "300", "40", "300", "-40")
    assert before == (folder/"working.json").read_bytes()
    run(*session, "track", "build", "600", "0", "700", "30")
    run(*session, "signal", "add", "650", "8", "--towards", "700", "30")
    assert "way=one-way heading_deg=1" in run(*session, "signal", "list")
    heading = int(run(*session, "signal", "list").split("heading_deg=")[1].split()[0])
    run(*session, "signal", "turn", "650", "8")
    assert f"way=one-way heading_deg={(heading + 180) % 360}\n" in run(*session, "signal", "list")
    run(*session, "signal", "turn", "650", "8")
    assert "one-way" not in run(*session, "signal", "list")
    assert "Remove the signals" in run(*session, "track", "undo", fail=True)
    run(*session, "signal", "remove", "650", "8")
    run(*session, "track", "undo")
    assert "tracks=5" in run(*session, "world", "status")
    print("PASS preview, one-way signals and undo")

    full = run("help")
    assert full == run("--help") == run("-h")
    for topic in ("world create", "world save", "world load", "world status", "track build", "track preview",
                  "track undo", "track list", "signal add", "signal turn", "signal remove", "signal list", "block list", "route find",
                  "simulation run", "map render", "shell", "--script", "--session", "exit", "SEED"):
        detail = run("help", *topic.split())
        assert topic in detail and topic in full and len(detail.splitlines()) >= 2, topic
    group = run("help", "signal")
    assert "signal add" in group and "signal remove" in group and "track build" not in group
    assert "20 ticks" in run("help", "simulation", "run") and "--towards" in run("signal", "add", "--help")
    assert "12345" in run("shell", stdin="help world create\nexit\n")
    assert "Unknown help topic" in run("help", "bogus", fail=True)
    assert "seed=46" in run("shell", stdin="world create --seed 46\nworld status\nexit\n")
    print("PASS help and shell")

    custom = run("--script", "-", stdin="""world create --width 100 --snap 2 --min-track 4 --min-radius 15
track build -50 10000 0 10000
world save custom.json
world status
""")
    saved = ("--session", "custom.json")
    assert run(*saved, "world", "status").strip() in custom and "snap_m=2 min_track_m=4 min_radius_m=15" in custom
    assert "Outside" in run(*saved, "track", "build", "20", "10040", "51", "10040", fail=True)
    assert "positive" in run("world", "create", "--clearance", "0", fail=True)
    assert "Unknown world option" in run("world", "create", "--cars", "2", fail=True)
    assert "pine_forest=True" in run("--script", "-", stdin="world create --pine-crossing\nworld status\ntrack undo\n")
    for version in (1, 2, 3, 4, 5):
        (folder/"old.json").write_text(json.dumps(dict(Version=version, Seed=12345, Tick=0, Edits=[])))
        assert f"format {version}" in run("--session", "old.json", "world", "status", fail=True)
    for text in ("", "[]", "{", "{}", "null", '{"Version":6}', '{"Version":6,"Seed":1,"Tick":0,"Railway":null}'):
        (folder/"junk.json").write_text(text)
        assert run("--session", "junk.json", "world", "status", fail=True).strip(), text
    print("PASS custom rules, Pine Crossing and rejected old or broken saves")
