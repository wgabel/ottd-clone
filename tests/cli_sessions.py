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
    commands = """world create --seed 12345
track build -180 200 180 200
track loop 0 202
train dispatch --pair --delay-ms 8000
simulation advance 18000
train list
signal list
map render 0 210 420
world save "copy one.json"
"""
    output = run(*session, "--script", "-", stdin=commands)
    assert "waiting=True" in output and "4750" in output and "STOP" in output
    assert "red" in output and "blue" in output
    snapshot = run(*session, "train", "list")
    assert snapshot in output
    run(*session, "simulation", "advance", "4750")
    assert run(*session, "signal", "list").count("CLEAR") == 2
    run(*session, "world", "load", "copy one.json")
    assert run(*session, "train", "list") == snapshot
    before = (folder/"working.json").read_bytes()
    run(*session, "track", "undo", fail=True)
    run(*session, "simulation", "advance", "-1", fail=True)
    run(*session, "simulation", "advance", str(2**63-1), fail=True)
    (folder/"bad.json").write_text('{"Version":999}')
    run(*session, "world", "load", "bad.json", fail=True)
    assert before == (folder/"working.json").read_bytes()
    run(*session, "train", "recall")
    run(*session, "track", "undo")
    assert "routes=1" in run(*session, "world", "status")
    print("PASS cross-process persistence, release, invalid input and recall")
    scenario = folder/"turnout.txt"
    scenario.write_text("""# player-built branch
world create --seed 46
track build -100 60 100 60
track turnout 0 60 40 80
route list
route select 1
train dispatch
simulation advance 4700
train list
""")
    assert "x_m=-20.500" in run("--script", str(scenario))
    assert "line 2" in run("--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert "seed=46" in run("shell", stdin="world create --seed 46\nworld status\nexit\n")
    print("PASS custom construction, route selection, script errors and shell")
    # A save is a closed set of gameplay edits. Never execute arbitrary script commands from it.
    saved = json.loads((folder/"copy one.json").read_text())
    saved["Edits"][0]["Args"] = ["world", "save", "unexpected.json"]
    (folder/"unsafe.json").write_text(json.dumps(saved))
    run("world", "load", "unsafe.json", fail=True)
    assert not (folder/"unexpected.json").exists()
    run(*session, "--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert "routes=1" in run(*session, "world", "status")
    print("PASS restricted replay and failed script rollback")
    curved = """world create --seed 334
track build -50 55 -10 55
track preview build -10 55 30 75
track build -10 55 30 75
simulation advance 450
train dispatch
simulation advance 1500
world save curve.json
train list
"""
    observed = run("--script", "-", stdin=curved)
    assert "valid=True" in observed
    resumed = run("--script", "-", stdin="world load curve.json\ntrain list\n")
    assert observed.split("train=red")[-1] == resumed.split("train=red")[-1]
    assert "tick_ms=1950" in resumed and "tracks=2" in resumed
    print("PASS preview, curved route and nonzero dispatch time round-trip")

    full = run("help")
    assert full == run("--help") == run("-h")
    for topic in ("world create", "world save", "world load", "world status", "track build",
                  "track turnout", "track loop", "track undo", "track list", "track preview build",
                  "track preview loop", "track preview turnout", "route list", "route select",
                  "route next", "train dispatch", "train recall", "train list", "signal list",
                  "simulation advance", "map render", "shell", "--script", "--session", "exit",
                  "--train", "--built-train", "--branch", "--through", "--loop", "--signals", "SEED"):
        detail = run("help", *topic.split())
        assert topic in detail and topic in full and len(detail.splitlines()) >= 2, topic
    group = run("help", "track")
    assert "track build" in group and "track preview loop" in group and "train dispatch" not in group
    dispatch = run("train", "dispatch", "--help")
    assert "--delay-ms" in dispatch and "milliseconds" in dispatch and "--pair" in dispatch
    assert "12345" in run("shell", stdin="help world create\nexit\n")
    assert "Unknown help topic" in run("help", "bogus", fail=True)
    assert run("--signals", "--help") == run("help", "--signals")
    before = (folder/"working.json").read_bytes()
    assert run(*session, "help", "train", "dispatch") == dispatch
    assert (folder/"working.json").read_bytes() == before
    print("PASS help catalog, topics, shell, aliases and unknown topic")
    open_world = run("--script", "-", stdin="""world create
world status
track build -50000 0 50000 0
track list
""")
    assert "width_m=open height_m=open timber=False" in open_world
    custom = run("--script", "-", stdin="""world create --width 100 --cars 2 --dwell-ms 700 --speed-mps 5 --snap 2 --min-track 4 --min-radius 15
track build -50 10000 0 10000
train dispatch
simulation advance 4800
world save custom.json
world status
train list
""")
    saved = ("--session", "custom.json")
    assert run(*saved, "world", "status").strip() in custom
    assert "next_ms=700" in custom
    assert "26.005 m" in run(*saved, "help", "train", "dispatch")
    assert "min_route_mm=26005" in custom and "snap_m=2 min_track_m=4" in custom
    assert "Outside" in run(*saved, "track", "build", "0", "10000", "51", "10000", fail=True)
    assert "positive" in run("world", "create", "--cars", "0", fail=True)
    run("--script", "-", stdin="""world create --loop-straight 50 --cars 2
track build -80 1500 80 1500
track loop 0 1502
train dispatch --pair
""")
    (folder/"old.json").write_text(json.dumps(dict(Version=1, Seed=12345, Tick=0, Edits=[])))
    old = run("--session", "old.json", "world", "status")
    assert "timber=True" in old and "min_loop_mm=240000" in old
    print("PASS open world, custom rules, short loop and legacy replay")

    # Three numbered trains on two loops. The example must stay runnable.
    example = run("--script", str(root/"examples/traffic.rail"))
    assert "reason=\"loop1-loop2 held by train" in example and "state=Queued" in example
    traffic = """world create
track build 0 0 600 0
track build 600 0 1200 0
track loop 300 2
track loop 900 2
train add
train add --at end --delay-ms 2500
simulation advance 30000
train add
simulation advance 47123
world save traffic.json
train list
block list
signal list
"""
    live = run("--script", "-", stdin=traffic)
    fleet = ("--session", "traffic.json")
    for query in (("train", "list"), ("block", "list"), ("signal", "list")):
        observed = run(*fleet, *query)
        assert observed and observed in live
    assert json.loads((folder/"traffic.json").read_text())["Version"] == 3
    before = (folder/"traffic.json").read_bytes()
    for bad, reason in ((("add", "--at", "middle"), "--at start"), (("add", "--delay-ms", "-1"), "nonnegative"),
                        (("add", "--delay-ms"), "Missing value"), (("add", "--at", "end", "--at", "end"), "Duplicate"),
                        (("add", "--speed", "1"), "Unknown train option"), (("remove", "9"), "Unknown train"),
                        (("dispatch",), "Recall")):
        assert reason in run(*fleet, "train", *bad, fail=True)
    assert "Recall" in run(*fleet, "track", "undo", fail=True)
    assert "Recall" in run(*fleet, "track", "build", "1200", "0", "1300", "0", fail=True)
    assert (folder/"traffic.json").read_bytes() == before
    # One long run and two processes must agree.
    straight = run("--script", "-", stdin="world load traffic.json\nsimulation advance 600000\ntrain list\nblock list\n")
    run(*fleet, "simulation", "advance", "250000")
    run(*fleet, "simulation", "advance", "350000")
    assert run(*fleet, "train", "list") + run(*fleet, "block", "list") in straight
    run(*fleet, "train", "remove", "2")
    assert "train=2 " not in run(*fleet, "train", "list") and "train=2" not in run(*fleet, "block", "list")
    run(*fleet, "train", "recall")
    assert "blocks=0" in run(*fleet, "block", "list")
    assert "at most 1 " in run("--script", "-", stdin="track build 0 0 400 0\ntrain add\ntrain add\n", fail=True)
    print("PASS numbered trains, waits, blocks, invalid input, version 3 saves and split advances")

    # A version 2 file keeps its rules and paired service.
    old = json.loads((folder/"custom.json").read_text())
    old["Version"] = 2
    (folder/"v2.json").write_text(json.dumps(old))
    assert run("--session", "v2.json", "train", "list") == run("--session", "custom.json", "train", "list")
    old["Version"] = 4
    (folder/"v4.json").write_text(json.dumps(old))
    assert "unsupported" in run("--session", "v4.json", "world", "status", fail=True)
    print("PASS version 2 saves load and unknown versions are rejected")
