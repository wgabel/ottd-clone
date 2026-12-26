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
    assert json.loads((folder/"working.json").read_text())["Version"] == 15
    print("PASS save, load and queries across processes")

    # Two trains pass each other. Every command runs in its own process and continues from the saved game.
    example = run("--script", str(root/"examples/two-trains.rail"))
    assert "state=waiting at=400.000,0.000" in example and "waiting_for_block=3 held_by_train=2" in example
    assert example.count("state=parked") == 2 and "@" in example and "D" in example
    game = ("--session", "trains.json")
    setup = (root/"examples/two-trains.rail").read_text().split("# Train 1 reached")[0]
    run(*game, "--script", "-", stdin=setup)
    for _ in range(7): run(*game, "simulation", "run", "100")
    assert run(*game, "train", "list") in example and run(*game, "block", "list") in example and run(*game, "signal", "list") in example
    saved = (folder/"trains.json").read_bytes()
    for command, reason in (("depot add 300 0", "No open end"), ("depot add 0 0", "already a depot"), ("depot remove 9", "no depot 9"),
                            ("depot remove 2", "occupies"), ("train create 9", "no depot 9"), ("train attach 1 open", "parked"),
                            ("train attach 1 boiler", "Unknown vehicle"), ("train attach 1 open 0", "positive"), ("train send 1 9", "no depot 9"),
                            ("train send 9 1", "no train 9"), ("train start 1", "already running"), ("train stop 9", "no train 9"),
                            ("signal remove 400 0", "occupies"), ("signal add 500 0", "occupies"), ("track undo", "occupies"),
                            ("track build 600 0 640 0", "depot"), ("track build 500 0 540 -20", "occupies")):
        error = run(*game, *command.split(), fail=True)
        assert reason in error, (command, error)
    assert saved == (folder/"trains.json").read_bytes()
    run(*game, "train", "stop", "2")
    run(*game, "simulation", "run", "400")
    assert "train=2 state=stopped" in run(*game, "train", "list")
    run(*game, "train", "remove", "2")
    run(*game, "simulation", "run", "2000")
    listed = run(*game, "train", "list")
    assert "train=1 state=parked at=depot2" in listed and "train=2" not in listed
    run(*game, "depot", "remove", "1")
    assert "depot=1" not in run(*game, "depot", "list") and "trains=1" in run(*game, "depot", "list")
    print("PASS two trains, waiting, refusals, stopping and removing across processes")

    # Track climbs hills, a train follows it in new processes and mountains refuse track.
    hills = run("--script", str(root/"examples/hills.rail"))
    for reason in ("Too steep, 7.8%. The limit is 7%", "More than 6 m below the land", "Rock. Go around it"): assert reason in hills, reason
    assert "heights_m=7.627,14.397" in hills and "height_m=11.519" in hills and "state=parked at=depot2" in hills and "#" in hills
    climb = ("--session", "hills.json")
    run(*climb, "--script", "-", stdin=(root/"examples/hills.rail").read_text().split("simulation run 900")[0] + "simulation run 450\n")
    run(*climb, "simulation", "run", "450")
    assert run(*climb, "train", "list") in hills and run(*climb, "track", "list") in hills
    assert "mountains=medium rock_height_m=40 rock_slope_percent=58 max_slope_percent=7 max_digging_m=6" in run(*climb, "world", "status")
    assert run(*climb, "land", "show", "8233", "10356") == "at=8233,10356 height_m=14.397 rock=False water=False\n"
    before = (folder/"hills.json").read_bytes()
    assert "Too steep" in run(*climb, "track", "build", "7600", "9900", "7760", "9900", fail=True)
    assert "Rock" in run(*climb, "track", "build", "8300", "10000", "8420", "10000", fail=True)
    assert before == (folder/"hills.json").read_bytes()
    limits = "world create --craters none --max-slope {} --max-digging {} --rock-height {}\ntrack preview 7600 9900 7760 9900\nworld status\n"
    assert "valid=True" in run("--script", "-", stdin=limits.format(8, 20, 500)) and "valid=False" in run("--script", "-", stdin=limits.format(7, 20, 500))
    assert "valid=True" in run("--script", "-", stdin="world create --craters none --mountains flat\ntrack preview 8300 10000 8420 10000\n")
    assert "Choose flat, low, medium, tall" in run("world", "create", "--mountains", "huge", fail=True)
    assert "always flat" in run("world", "create", "--pine-crossing", "--mountains", "tall", fail=True)
    assert "rock limits" in run("world", "create", "--rock-height", "0", fail=True)
    print("PASS hills, mountains and their limits across processes")

    # Track goes round a lake and a train follows it in new processes. Swamps never stop anybody.
    lakes = run("--script", str(root/"examples/lakes.rail"))
    assert lakes.count('reason="Water. Go around it"') == 2 and "at=-400,-2200 height_m=0.000 rock=False water=True" in lakes
    assert "at=-400,-2200 height_m=0.000 rock=False water=False" in lakes and "state=parked at=depot2" in lakes and "~~~~" in lakes
    shore = ("--session", "lakes.json")
    run(*shore, "--script", "-", stdin=(root/"examples/lakes.rail").read_text().split("simulation run 300")[0] + "simulation run 170\n")
    before = (folder/"lakes.json").read_bytes()
    assert "Water. Go around it" in run(*shore, "track", "build", "-560", "-2300", "-400", "-2250", fail=True) and before == (folder/"lakes.json").read_bytes()
    run(*shore, "simulation", "run", "130")
    assert run(*shore, "train", "list") in lakes and "lakes=medium" in run(*shore, "world", "status")
    for amount in ("none", "few", "medium", "many"): assert f"lakes={amount}" in run("--script", "-", stdin=f"world create --lakes {amount}\nworld status\n").split(), amount
    assert "Choose none, few, medium, many" in run("world", "create", "--lakes", "huge", fail=True)
    assert "no lakes" in run("world", "create", "--pine-crossing", "--lakes", "few", fail=True)
    print("PASS lakes across processes")

    # The complete game: a start with a farm and a train, trade, steel for track and wagons, coal and a contract. Every step is a new process.
    whole = run("--script", str(root/"examples/game.rail"))
    assert "stations=1 people=0/10 contracts_offered=0" in whole and 'actor=2 kind="Coal mine" at=-940,-2550 trade=1food->2coal' in whole
    assert "steel_t=9 steel_at_hand_t=40" in whole and "steel_t=31 spare_track_m=74.144" in whole and 'kind="Your farm" goods_t=coal:40,steel:40,food:60' in whole
    assert "route=1+food,2-food+coal,3-coal-iron-scrap+steel,2-food+coal,1-coal+food,2-food+coal" in whole and 'kind="Steelworks" goods_t=steel:13' in whole
    assert "wagons=open:2,covered:1,flat:1" in whole and "contract=1 stage=offered" in whole and "contract=1 stage=taken" in whole and "steel_back_t=2" in whole
    game = ("--session", "game.json")
    first = (root/"examples/game.rail").read_text().split("# Coal has bought steel")[0]
    run(*game, "--script", "-", stdin=first)
    before = (folder/"game.json").read_bytes()
    for command, reason in (("track build -9000 0 -6000 0", "Needs 30 t of steel. Connected stations have 0 t"), ("station add 0 0", "No track"),
                            ("station remove 1", "Train 1 stops here"), ("station remove 7", "no station 7"),
                            ("train route 1 1", "at least two"), ("train route 1 1 1+coal", "twice in a row"), ("train route 1 1 9", "no station 9"), ("train route 1 1+wood 2", "Unknown goods 'wood'"),
                            ("train route 1 1+coal+coal 2", "twice"), ("train route 1", "Stop the train"), ("train route 5 1 2", "no train 5"), ("train attach 1 open", "parked"),
                            ("contract accept 1", "no contract 1"), ("card take 1", "no cards"), ("card play 1 depot 1", "no card 1"), ("card play 1 depot 1 round", "Unknown vehicle"), ("card play 1 sofa 1", "Unknown command"),
                            ("track remove -571 -2362", "Remove the station"), ("track remove -400 -2230 -571 -2362", "occupies"), ("track remove 0 0", "No track")):
        error = run(*game, *command.split(), fail=True)
        assert reason in error, (command, error)
    assert "valid=False" in run(*game, "track", "check", "-571", "-2362") and before == (folder/"game.json").read_bytes()
    for _ in range(4): run(*game, "simulation", "run", "475")
    for listed in ("train", "actor", "station"): assert run(*game, listed, "list") in whole, listed
    run(*game, "train", "send", "1", "1")
    run(*game, "simulation", "run", "4000")
    assert "state=parked at=depot1" in run(*game, "train", "list") and "steel_t=37" in run(*game, "world", "status")
    assert "at most 8 wagons" in run(*game, "train", "attach", "1", "flat", "8", fail=True)
    run(*game, "train", "attach", "1", "flat")
    assert "steel_t=32" in run(*game, "world", "status")
    run(*game, "train", "detach", "1", "flat")
    assert "steel_t=37" in run(*game, "world", "status")
    run(*game, "simulation", "run", "4000")
    run(*game, "contract", "accept", "1")
    assert "already" in run(*game, "contract", "accept", "1", fail=True) and "contract=1 stage=taken" in run(*game, "contract", "list")
    # A city grows in steps and wants more kinds of goods, and a locomotive costs steel. The second half continues from a save.
    grown = run("--script", str(root/"examples/growing-city.rail"))
    for text in ("trade=1food size=0 needs_t=food:0/60 next_step_adds=none", "trade=1food size=2 needs_t=food:0/60 next_step_adds=coal",
                 "trade=1food,1coal size=5 needs_t=food:0/60,coal:120/60 next_step_adds=steel", "trade=1food,1coal,1steel size=7", "hand=7"): assert text in grown, text
    lines, city = (root/"examples/growing-city.rail").read_text().splitlines(), ("--session", "city.json")
    half = lines.index("simulation run 12000") + 1
    run(*city, "--script", "-", stdin="\n".join(lines[:half]))
    steel = lambda: run(*city, "world", "status").split(" steel_t=")[1].split()[0]
    assert steel() == "91" and "can have one locomotive" in run(*city, "train", "attach", "2", "locomotive", fail=True)
    run(*city, "train", "detach", "2", "locomotive")
    assert steel() == "111"
    run(*city, "train", "attach", "2", "locomotive")
    assert steel() == "91"
    run(*city, "--script", "-", stdin="\n".join(lines[half:]))
    for listed in ("train", "actor", "station"): assert run(*city, listed, "list") in grown, listed
    # Too little steel buys nothing. A spare locomotive is used first.
    poor = "world create --game --craters none --start-steel 19 --start-locomotives {}\ntrain create 1\ntrain attach 2 locomotive\nworld status\n"
    assert "20 t of steel" in run("--script", "-", stdin=poor.format(0), fail=True)
    assert "steel_t=19 spare_track_m=0.000 spare_locomotives=0" in run("--script", "-", stdin=poor.format(1))
    print("PASS a growing city and the price of a locomotive across processes")
    small = run("--script", "-", stdin="world create --game --people-goal 7 --start-food 9 --start-coal 8 --start-steel 1 --start-track 99 --start-wagons 2 --wagon-limit 3 --stop-time 1\nworld status\n")
    assert "people_goal=7 start_food_t=9 start_coal_t=8 start_steel_t=1 start_track_m=99 start_locomotives=0 start_wagons=2 wagon_limit=3 stop_time_s=1" in small
    assert "needs --game" in run("world", "create", "--people-goal", "7", fail=True) and "no actors" in run("world", "create", "--game", "--pine-crossing", "--mountains", "flat", fail=True)
    print("PASS the complete game across processes, its supplies and refusals")

    # Straight track and bends follow guiding lines, also in a later process and with other steps.
    curves = run("--script", str(root/"examples/curves.rail"))
    for text in ("track=4 start=-50.000,249.999 end=-0.000,200.000 length_m=78.539 joins_start=track3@78.540 joins_end=track1@0.000",
                 "start=200.000,200.000 end=250.000,280.000 radius_m=31.3-128.1", "start=200.000,200.000 end=280.000,250.000 radius_m=31.3-128.1",
                 "track=8 start=100.000,0.000 end=-0.000,100.000 length_m=157.080 joins_start=track5@400.000 joins_end=track6@157.080"): assert text in curves, text
    bends = ("--session", "bends.json")
    run(*bends, "--script", "-", stdin="world create --craters none --mountains flat --step 8 --step-angle 45\ntrack straight 3 3 199 20\nsimulation run 9\n")
    assert "start=0.000,0.000 end=200.000,0.000" in run(*bends, "track", "list") and "step_m=8 step_angle_deg=45" in run(*bends, "world", "status")
    assert "start=104.000,0.000 end=168.000,-64.000 radius_m=64.0-64.0" in run(*bends, "track", "preview", "curve", "103", "1", "169", "3", "166", "-63")
    run(*bends, "track", "curve", "103", "1", "169", "3", "166", "-63")
    assert "joins_start=track1@104.000" in run(*bends, "track", "list")
    assert "Minimum radius 30 m. Here it would be 24 m" in run(*bends, "track", "curve", "0", "80", "24", "80", "24", "104", fail=True)
    run(*bends, "track", "curve", "0", "80", "24", "80", fail=True)
    assert "divides 90" in run("world", "create", "--step-angle", "40", fail=True)
    print("PASS straight track and bends along guiding lines")

    # A line is changed beside its station. The report of the same session opens like a save.
    change = run("--script", str(root/"examples/change-line.rail"))
    for text in ('valid=False length_m=800.000 parts=track2:0.000-800.000 steel_back_t=8 reason="Remove the station on this track first."',
                 'valid=True length_m=300.000 parts=track2:500.000-800.000 steel_back_t=3 reason="none"', 'valid=True length_m=100.000 parts=track2:20.000-120.000 steel_back_t=1 reason="none"',
                 "station=2 at=980.000,-60.000 track=3"): assert text in change, text
    line = ("--session", "line.json")
    run(*line, "--script", "-", stdin=(root/"examples/change-line.rail").read_text().split("# Remove only")[0] + "simulation run 7\ndepot add 580 -60\ntrain create 1\n")
    assert "at least 8 m" in run(*line, "track", "remove", "700", "-60", "704", "-60", fail=True)
    assert "depot" in run(*line, "track", "remove", "580", "-60", "700", "-60", fail=True)
    run(*line, "track", "remove", "600", "-60", "700", "-60")
    assert "length_m=20.000" in run(*line, "track", "check", "590", "-60") and run(*line, "station", "list") in change
    run(*line, "--script", "-", stdin="train detach 1 covered\nreport write report.json\n")
    report = run("report", "show", "report.json")
    assert "seed=3 tick=7" in report and "Train 1: is parked in depot 1" in report and "tick=7 train detach 1 covered" in report, report
    assert run("--script", "-", stdin="world load report.json\ntrain list\n").endswith(run(*line, "train", "list"))
    assert "not a report" in run("report", "show", "line.json", fail=True)
    print("PASS removing parts and stretches of track, and reports")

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
    run(*session, "--script", "-", stdin="world create --craters none\ntrack build 0 0 0 0\n", fail=True)
    assert "line 2" in run("--script", "-", stdin="world create --craters none\ntrack build 0 0 0 0\n", fail=True)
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
    assert f"way=one-way heading_deg={(heading + 180) % 360} light=green\n" in run(*session, "signal", "list")
    run(*session, "signal", "turn", "650", "8")
    assert "one-way" not in run(*session, "signal", "list")
    assert "Remove the signals" in run(*session, "track", "undo", fail=True)
    run(*session, "signal", "remove", "650", "8")
    run(*session, "track", "undo")
    assert "tracks=5" in run(*session, "world", "status")
    print("PASS preview, one-way signals and undo")

    full = run("help")
    assert full == run("--help") == run("-h")
    for topic in ("world create", "world save", "world load", "world status", "track build", "track straight", "track curve", "track preview",
                  "report write", "report show", "track undo", "track remove", "track check", "track list", "station add", "station remove", "station list", "actor list", "contract list", "contract accept", "card list", "card take", "card play", "train route", "land show", "signal add", "depot add", "depot remove", "depot list", "train create", "train attach", "train detach", "train send",
                  "train stop", "train start", "train remove", "train list", "signal turn", "signal remove", "signal list", "block list", "route find",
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

    custom = run("--script", "-", stdin="""world create --craters none --width 100 --snap 2 --min-track 4 --min-radius 15
track build -50 10000 0 10000
world save custom.json
world status
""")
    saved = ("--session", "custom.json")
    assert run(*saved, "world", "status").strip() in custom and "snap_m=2 min_track_m=4 min_radius_m=15" in custom
    assert "Outside" in run(*saved, "track", "build", "20", "10040", "51", "10040", fail=True)
    assert "positive" in run("world", "create", "--clearance", "0", fail=True)
    assert "slower than 130 m/s" in run("world", "create", "--speed", "130", fail=True)
    assert "speed_mps=129" in run("--script", "-", stdin="world create --speed 129\nworld status\n")
    for style in ("autumn-steppe", "cold-valley", "violet-desert"):
        run("--script", "-", stdin=f"world create --seed 8 --style {style} --craters none\ntrack build 0 0 100 0\nsimulation run 77\nworld save style.json\n")
        assert f"seed=8 style={style} tick=77" in run("--session", "style.json", "world", "status")
    assert run("shell", stdin="world create --seed 8\nworld status\nexit\n") == run("shell", stdin="world create --seed 8\nworld status\nexit\n")
    assert "Choose autumn-steppe, cold-valley, violet-desert" in run("world", "create", "--style", "swamp", fail=True)
    assert "Missing value" in run("world", "create", "--style", fail=True)
    assert "Unknown world option" in run("world", "create", "--cars", "2", fail=True)
    assert "pine_forest=True" in run("--script", "-", stdin="world create --pine-crossing --craters none\nworld status\ntrack undo\n")
    for version in range(1, 15):
        (folder/"old.json").write_text(json.dumps(dict(Version=version, Seed=12345, Tick=0, Edits=[])))
        assert f"format {version}" in run("--session", "old.json", "world", "status", fail=True)
    for text in ("", "[]", "{", "{}", "null", '{"Version":11}', '{"Version":11,"Seed":1,"Tick":0,"Railway":null}'):
        (folder/"junk.json").write_text(text)
        assert run("--session", "junk.json", "world", "status", fail=True).strip(), text
    print("PASS custom rules, Pine Crossing and rejected old or broken saves")
