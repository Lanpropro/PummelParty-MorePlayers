"""Static inspector for local Pummel Party editor minigames. No game code is loaded."""
import argparse
import hashlib
import json
import math
import struct
from datetime import date
from pathlib import Path


GAME_SHA256 = "D7C62E9B45B16707E7DD19CB9AC9E31B731E63FAA5B687BDA3AFCF502652A517"


def check(condition):
    if not condition:
        raise ValueError("unsupported editor data")


def read_scene(path):
    """PMH 1.0, root omitted. Read hierarchy, component headers and size-prefixed properties."""
    check(path.stat().st_size <= 64 * 1024 * 1024)
    data = memoryview(path.read_bytes())
    pos = 0

    def take(size):
        nonlocal pos
        check(0 <= size <= len(data) - pos)
        pos += size
        return data[pos - size:pos]

    def number(size):
        return int.from_bytes(take(size), "little")

    def string():
        length = 0
        for shift in range(0, 35, 7):
            byte = number(1)
            length |= (byte & 127) << shift
            if byte < 128:
                return bytes(take(length)).decode("utf-8")
        raise ValueError("invalid string length")

    check(take(8) == b"\x03PMH\x01\x00\x00\x00")
    objects = []

    def children(parent_active):
        for _ in range(number(2)):
            string()  # name
            active = number(1)
            check(active <= 1)
            take(4)  # layer
            string()  # tag
            objects.append(parent_active and active)
            children(objects[-1])

    children(True)
    components = []
    for active in objects:
        string()  # object GUID
        for _ in range(number(4)):
            kind, guid, enabled = string(), string(), number(1)
            check(enabled <= 1)
            components.append((kind, guid, active and enabled))

    spawns, navigation = [], 0
    for kind, guid, active in components:
        fields = {}
        for _ in range(number(2)):
            key = string()
            value = take(number(4))
            if kind == "ModPlayerSpawn":
                check(key not in fields)
                fields[key] = value
        if not active:
            continue
        if kind == "ModAINavigation":
            navigation += 1
        if kind != "ModPlayerSpawn":
            continue
        check(fields.pop("guid") == b"$" + guid.encode() and len(guid) == 36)
        spec = dict(SharedSpawn="B", SpawnUsageType="I", AllowedPlayers="I", SpawnShape="I",
                    PlayerCountMask="I", SpawnDistribution="I", LineLength="f", Radius="f", Advanced="B")
        check(fields.keys() == spec.keys())
        v = {k: struct.unpack("<" + fmt, fields[k])[0] for k, fmt in spec.items()}
        check(v["SharedSpawn"] <= 1 and v["SpawnUsageType"] in (1, 2, 3) and v["AllowedPlayers"] <= 255
              and v["PlayerCountMask"] <= 255 and v["SpawnDistribution"] <= 1 and v["SpawnShape"] <= 2
              and all(math.isfinite(v[k]) and v[k] >= 0 for k in ("Radius", "LineLength")))
        spawns.append(v)
    check(pos == len(data) and spawns)
    return spawns, navigation


def inspect(folder, internal):
    def load(name):
        path = folder / (name + ".json")
        check(path.stat().st_size < 2_000_000)
        return json.loads(path.read_text(encoding="utf-8-sig"))

    item, meta = load("WorkshopItem"), load("Meta")
    definition, settings = load("MinigameDefinitionData"), load("ModSettings")
    check(item["Version"] == settings["Version"] == 0 and meta["ModType"] == 3
          and meta["MetaDataVersion"] in (0, 1) and meta.get("ModCreatedVersion", 0) in (0, 1))
    name, ident = definition["MinigameName"], str(item["publishedFileId"])
    check(isinstance(name, str) and name.strip() and ident.isdecimal() and 0 < int(ident) < 2**64
          and (internal or folder.parent.name == ident) and isinstance(item["isInternal"], bool))
    minimum, maximum = definition["MinPlayers"], definition["MaxPlayers"]
    check(type(minimum) is int and type(maximum) is int and 1 <= minimum <= maximum <= 8)
    control, player = settings["SimpleMinigameSettings"], settings["SimpleModPlayerSettings"]
    rounds, seconds, end = control["NumberOfRounds"], control["RoundDuration"], control["EndConditions"]
    camera, ranking, revive = control["ChosenPlayerType"], control["PlacementCondition"], player["respawnEnabled"]
    check(type(rounds) is int and type(end) is int and 1 <= rounds <= 20 and 0 < end <= 15
          and camera in (0, 1, 2) and ranking in (0, 1, 2, 3)
          and isinstance(revive, bool) and math.isfinite(seconds))
    spawns, ai = read_scene(folder / "MainScene.scene")
    initial = [v for v in spawns if v["SpawnUsageType"] & 1 and v["PlayerCountMask"] & 128]
    extra = [v for v in spawns if v["SpawnUsageType"] & 2]
    shape, extent = "独立起点", 0
    if not initial:
        shape = "无八人起点"
    elif any(v["AllowedPlayers"] != 255 for v in initial):
        shape = "限定编号"
    elif any(v["SharedSpawn"] for v in initial):
        v = initial[0]
        if len(initial) != 1:
            shape = "混合起点"
        elif v["SpawnShape"] == 0:
            shape = "同一坐标"
        elif v["SpawnDistribution"]:
            shape = "随机分布"
        elif v["SpawnShape"] == 1:
            shape, extent = "等距直线", v["LineLength"]
        else:
            shape, extent = "等距圆周", v["Radius"]
    return dict(name=name, id=ident, internal=internal, mismatch=item["isInternal"] != internal,
                limit=f"{minimum}–{maximum}", maxPlayers=maximum, total=len(spawns), count=len(initial), shape=shape,
                extent=extent, ai=ai, camera=["第三人称", "俯视", "双摇杆"][camera],
                revive=revive, respawns=len(extra),
                bound=any(v["AllowedPlayers"] != 255 or not v["PlayerCountMask"] & 128 for v in extra),
                rounds=rounds, duration=round(max(5, min(1200, seconds)), 1) if end & 1 else None,
                end=[label for i, label in enumerate(["计时", "得分", "剩余人数", "全员完赛"]) if end & (1 << i)],
                ranking=["高分", "低分", "完赛顺序", "生存顺序"][ranking])


def main():
    parser = argparse.ArgumentParser(description="只读检查内置编辑器小游戏与本机工坊作品")
    parser.add_argument("game", type=Path, help="游戏安装根目录")
    parser.add_argument("workshop", type=Path, help="工坊的 880940 目录")
    args = parser.parse_args()
    data = args.game / "PummelParty_Data"
    builtin = data / "StreamingAssets" / "InbuiltMods"
    assembly = data / "Managed" / "Assembly-CSharp.dll"
    if not (assembly.is_file() and builtin.is_dir() and args.workshop.is_dir()):
        parser.error("请核对游戏安装目录及工坊 880940 目录。")
    if hashlib.sha256(assembly.read_bytes()).hexdigest().upper() != GAME_SHA256:
        parser.error("游戏程序集与 1.14.1k（20246854）不匹配，未生成报告。")
    rows = []
    for root, internal in [(builtin, True), (args.workshop, False)]:
        for path in sorted(root.glob("*/Data/MinigameDefinitionData.json")):
            try:
                rows.append(inspect(path.parent, internal))
            except (OSError, ValueError, KeyError, TypeError, struct.error, RecursionError, OverflowError):
                ident = path.parent.parent.name
                rows.append(dict(name="未识别的关卡", id=ident if ident.isdecimal() else "—",
                                 internal=internal, skipped=True))
    # Only insert data as JSON, never executable markup supplied by a workshop author.
    records = json.dumps(rows, ensure_ascii=False, allow_nan=False).replace("<", r"\u003c")
    source = Path(__file__).resolve()
    out = (source.parents[1] / "work" / "editorreview" / "compatibility.html").resolve()
    if out.is_relative_to(args.game.resolve()) or out.is_relative_to(args.workshop.resolve()):
        parser.error("报告目录落在游戏或工坊目录内，未写入。")
    html = source.with_suffix(".html").read_text(encoding="utf-8")
    out.parent.mkdir(parents=True, exist_ok=True)
    out.write_text(html.replace("__DATE__", date.today().isoformat()).replace("__RECORDS__", records),
                   encoding="utf-8")
    print(f"内置 {sum(r['internal'] for r in rows)}，工坊 {sum(not r['internal'] for r in rows)}，"
          f"跳过 {sum('skipped' in r for r in rows)}，有效出生组件 {sum(r.get('total', 0) for r in rows)}")
    print(out.as_uri())


if __name__ == "__main__":
    main()
