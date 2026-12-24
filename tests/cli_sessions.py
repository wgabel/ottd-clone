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
track loop 0 198
train add
train add --at end --delay-ticks 160
simulation run 360
train list
signal list
map render 0 210 420
world save "copy one.json"
"""
    output = run(*session, "--script", "-", stdin=commands)
    assert "state=Waiting" in output and 'held by train 2"' in output and output.count("STOP") == 2
    snapshot = run(*session, "train", "list")
    assert snapshot in output
    # Train 2 stops in the loop 104 ticks later. Its last wagon frees the single track 25 ticks before that.
    run(*session, "simulation", "run", "78")
    assert run(*session, "signal", "list").count("CLEAR") == 0
    run(*session, "simulation", "run", "1")
    assert run(*session, "signal", "list").count("CLEAR") == 1
    run(*session, "world", "load", "copy one.json")
    assert run(*session, "train", "list") == snapshot
    before = (folder/"working.json").read_bytes()
    run(*session, "track", "undo", fail=True)
    run(*session, "simulation", "run", "-1", fail=True)
    run(*session, "simulation", "run", str(2**63-1), fail=True)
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
train add
simulation run 94
train list
""")
    assert "x_m=-20.500" in run("--script", str(scenario))
    assert "line 2" in run("--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert "seed=46" in run("shell", stdin="world create --seed 46\nworld status\nexit\n")
    print("PASS custom construction, route selection, script errors and shell")
    run(*session, "--script", "-", stdin="world create\ntrack build 0 0 0 0\n", fail=True)
    assert "routes=1" in run(*session, "world", "status")
    print("PASS failed script rollback")
    curved = """world create --seed 334
track build -50 55 -10 55
track preview build -10 55 30 75
track build -10 55 30 75
simulation run 9
train add
simulation run 30
world save curve.json
train list
"""
    observed = run("--script", "-", stdin=curved)
    assert "valid=True" in observed
    resumed = run("--script", "-", stdin="world load curve.json\ntrain list\n")
    assert observed.split("train=1")[-1] == resumed.split("train=1")[-1] and "train=1" in resumed
    assert "tick=39" in resumed and "tracks=2" in resumed
    print("PASS preview, curved route and nonzero start tick round-trip")

    full = run("help")
    assert full == run("--help") == run("-h")
    for topic in ("world create", "world save", "world load", "world status", "track build",
                  "track turnout", "track loop", "track undo", "track remove", "track list", "track preview build",
                  "track preview loop", "track preview turnout", "route list", "route select",
                  "route next", "train add", "train remove", "train recall", "train stop", "train start", "train assign", "train list", "block list", "signal list",
                  "simulation run", "map render", "shell", "--script", "--session", "exit", "SEED"):
        detail = run("help", *topic.split())
        assert topic in detail and topic in full and len(detail.splitlines()) >= 2, topic
    group = run("help", "track")
    assert "track build" in group and "track preview loop" in group and "train add" not in group
    adding = run("train", "add", "--help")
    assert "--delay-ticks" in adding and "--at start|end" in adding and "20 ticks" in run("help", "simulation", "run")
    assert "12345" in run("shell", stdin="help world create\nexit\n")
    assert "Unknown help topic" in run("help", "bogus", fail=True)
    # Commands of the former timetable are gone.
    for old in (("train", "dispatch"), ("simulation", "advance", "1000"), ("--signals", "18000"), ("--train", "0")):
        assert run(*old, fail=True).strip()
    before = (folder/"working.json").read_bytes()
    assert run(*session, "help", "train", "add") == adding
    assert (folder/"working.json").read_bytes() == before
    print("PASS help catalog, topics, shell, aliases and unknown topic")
    open_world = run("--script", "-", stdin="""world create
world status
track build -50000 0 50000 0
track list
""")
    assert "width_m=open height_m=open pine_forest=False" in open_world
    custom = run("--script", "-", stdin="""world create --width 100 --cars 2 --dwell-ticks 14 --speed-mps 5 --snap 2 --min-track 4 --min-radius 15
track build -50 10000 0 10000
train add
simulation run 96
world save custom.json
world status
train list
""")
    saved = ("--session", "custom.json")
    assert run(*saved, "world", "status").strip() in custom
    assert "next_ticks=14" in custom
    assert "26.25 m" in run(*saved, "help", "train", "add")
    assert "min_route_mm=26250" in custom and "snap_m=2 min_track_m=4" in custom
    assert "Outside" in run(*saved, "track", "build", "20", "10040", "51", "10040", fail=True)
    assert "positive" in run("world", "create", "--cars", "0", fail=True)
    run("--script", "-", stdin="""world create --loop-straight 50 --cars 2
track build -112 1500 112 1500
track loop 0 1502
train add
train add --at end
""")
    for version in (1, 2, 3, 4, 5):
        (folder/"old.json").write_text(json.dumps(dict(Version=version, Seed=12345, Tick=0, Edits=[])))
        assert f"format {version}" in run("--session", "old.json", "world", "status", fail=True)
    for text in ("", "[]", "{", "{}", "null"):
        (folder/"junk.json").write_text(text)
        assert run("--session", "junk.json", "world", "status", fail=True).strip()
    print("PASS open world, custom rules, short loop and rejected old or broken saves")

    # Three numbered trains on two loops. The example must stay runnable.
    example = run("--script", str(root/"examples/traffic.rail"))
    assert "held by train" in example and example.count("train=3 ") == 2
    traffic = """world create
track build 0 0 600 0
track build 600 0 1200 0
track loop 300 -2
track loop 900 -2
train add
train add --at end --delay-ticks 50
simulation run 600
train add
simulation run 943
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
    assert json.loads((folder/"traffic.json").read_text())["Version"] == 6
    before = (folder/"traffic.json").read_bytes()
    for bad, reason in ((("add", "--at", "middle"), "--at start"), (("add", "--delay-ticks", "-1"), "nonnegative"),
                        (("add", "--delay-ticks"), "Missing value"), (("add", "--at", "end", "--at", "end"), "Duplicate"),
                        (("add", "--speed", "1"), "Unknown train option"), (("remove", "9"), "Unknown train"),
                        (("recall", "--all"), "Unknown command")):
        assert reason in run(*fleet, "train", *bad, fail=True)
    assert "Train " in run(*fleet, "track", "remove", "1", fail=True)
    assert "Unknown track" in run(*fleet, "track", "remove", "9", fail=True)
    for bad in (("stop", "9"), ("start", "1"), ("assign", "9"), ("stop", "x")):
        assert run(*fleet, "train", *bad, fail=True).strip()
    assert (folder/"traffic.json").read_bytes() == before
    # One long run and two processes must agree.
    straight = run("--script", "-", stdin="world load traffic.json\nsimulation run 12000\ntrain list\nblock list\n")
    run(*fleet, "simulation", "run", "5000")
    run(*fleet, "simulation", "run", "7000")
    assert run(*fleet, "train", "list") + run(*fleet, "block", "list") in straight
    run(*fleet, "train", "remove", "2")
    assert "train=2 " not in run(*fleet, "train", "list") and "train=2" not in run(*fleet, "block", "list")
    run(*fleet, "train", "recall")
    assert run(*fleet, "block", "list").count("train=none") == len(run(*fleet, "block", "list").splitlines())
    assert "Add a passing loop" in run("--script", "-", stdin="track build 0 0 400 0\ntrain add\ntrain add\n", fail=True)
    print("PASS numbered trains, waits, blocks, invalid input, saves and split runs")

    # A branch and the main line share one loop. The example must stay runnable.
    branch = run("--script", str(root/"examples/branch.rail"))
    assert "to=550.000,100.000" in branch and "to=0.000,0.000" in branch and "block=switch3" in branch
    run("--script", "-", stdin=(root/"examples/branch.rail").read_text() + "world save branch.json\n")
    both = ("--session", "branch.json")
    run(*both, "simulation", "run", "36000")
    assert all(int(line.split("trips=")[1].split()[0]) > 5 for line in run(*both, "train", "list").splitlines() if line.startswith("train="))
    run(*both, "train", "recall", "--selected")
    assert "trains=0" in run(*both, "train", "list")
    assert "No trains" in run(*both, "train", "recall", "--selected", fail=True)

    # The desktop client's starting world is an ordinary game.
    pine = ("--session", "pine.json")
    run(*pine, "world", "create", "--pine-crossing")
    run(*pine, "simulation", "run", "446")
    assert "next_ticks=60 trips=1" in run(*pine, "train", "list")
    assert "Train 1" in run(*pine, "track", "undo", fail=True)
    run(*pine, "train", "recall")
    assert "tracks=3" in run(*pine, "track", "undo")
    print("PASS branch traffic, recall by line and the Pine Crossing world")

    # Stop a train, build around it and join two lines. The example must stay runnable.
    growing = run("--script", str(root/"examples/growing.rail"))
    assert "routes=2 " in growing and "routes=1 " in growing and "jammed=True" not in growing
    assert all(int(line.split("trips=")[1].split()[0]) > 0 for line in growing.splitlines() if line.startswith("train="))
    grow = ("--session", "grow.json")
    run(*grow, "--script", "-", stdin="track build 0 0 600 0\ntrain add\nsimulation run 300\n")
    assert "Stop it" in run(*grow, "track", "loop", "400", "-2", fail=True)
    run(*grow, "train", "stop", "1")
    assert "state=Held" in run(*grow, "train", "list") and "already stopped" in run(*grow, "train", "stop", "1", fail=True)
    held = run(*grow, "train", "list").split("x_m=")[1].split()[0]
    run(*grow, "simulation", "run", "500")
    assert held == run(*grow, "train", "list").split("x_m=")[1].split()[0]
    run(*grow, "track", "loop", "400", "-2")
    assert "Train 1" in run(*grow, "track", "remove", "1", fail=True)
    run(*grow, "track", "remove", "2")
    run(*grow, "train", "start", "all")
    run(*grow, "simulation", "run", "1000")
    assert "trips=1 " in run(*grow, "train", "list")
    print("PASS stop, build around a train, join lines and demolish")
