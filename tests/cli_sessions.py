"""Black-box checks. Run after dotnet build -c Release from the repository root."""
import pathlib, subprocess, tempfile, json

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
    assert observed.split("train=timber")[-1] == resumed.split("train=timber")[-1]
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
