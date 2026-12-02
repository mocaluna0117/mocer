#!/usr/bin/env python3
"""
走りの記録（DriveRecorder が書く CSV）を読んで、ドリフトの様子をまとめる。

使い方:
  python3 Tools/drive_log_summary.py                 いちばん新しい記録をまとめる
  python3 Tools/drive_log_summary.py --list          記録の一覧
  python3 Tools/drive_log_summary.py ファイル名      その記録をまとめる（フォルダの中の名前だけでもよい）
  python3 Tools/drive_log_summary.py ファイル名 --at 123.4   その時刻の前後の経過を細かく出す

記録の場所: ~/Library/Application Support/DefaultCompany/MOCER/drive_logs
（記録は読むだけで、書き換えない）
"""
import argparse
import csv
import os
import sys

DEFAULT_FOLDER = os.path.expanduser("~/Library/Application Support/DefaultCompany/MOCER/drive_logs")

# ドリフトとみなす角度・速さ
DRIFT_START_DEG = 15.0   # これより深いとドリフト
DRIFT_END_DEG = 10.0     # これより浅い状態が続いたら終わり
DRIFT_END_HOLD = 0.2     # 終わりとみなす長さ [秒]
DRIFT_MIN_KMH = 15.0
DRIFT_MIN_SEC = 0.3
SPIN_DEG = 80.0          # ここまで回ったらスピン
TIRE_WORN_PCT = 80.0     # 後輪の摩耗がこれ以上なら「すり減っている」（ゲームの「交換どき」と同じ。TireShop.ReplaceSoonWear）
LOWGRIP_PAUSE = 0.2      # グリップの落ち具合がこれ以上だと、ドリフト補助がお休みする（DriveAssist.DriftStartMaxLowGrip）


def load(path):
    """先頭の説明（# の行）と、各行（列名 → 値）を読む。数字の列は float にする。"""
    notes, rows = [], []
    with open(path, encoding="utf-8") as f:
        lines = f.read().splitlines()
    data_lines = []
    for line in lines:
        if line.startswith("#"):
            notes.append(line[1:])
        else:
            data_lines.append(line)
    for r in csv.DictReader(data_lines):
        row = {}
        for k, v in r.items():
            if k in ("ev", "dev"):
                row[k] = v or ""
            else:
                try:
                    row[k] = float(v) if v != "" else None
                except ValueError:
                    row[k] = None
        rows.append(row)
    return notes, rows


def keys_text(r):
    """押していたキーを短い記号で表す（←→=ハンドル ↑=アクセル ↓=ブレーキ S=サイドブレーキ）。"""
    s = ""
    if r["in_steer"] is not None:
        if r["in_steer"] > 0.2:
            s += "→"
        elif r["in_steer"] < -0.2:
            s += "←"
    if (r["in_thr"] or 0) > 0.1:
        s += "↑"
    if (r["in_brk"] or 0) > 0.1:
        s += "↓"
    if (r["in_hb"] or 0) > 0.5:
        s += "S"
    return s or "・"


def key_role(r):
    """ドリフト中の←→が、カウンター（外向き）か、曲がる向き（内向き）か、押していないか。
    ドリフト角は「右へ流れていると+」= 左へ向きを変えている。カウンターは流れている向きと同じ側へ切る。"""
    st, d = r["in_steer"] or 0.0, r["drift"] or 0.0
    if abs(st) < 0.2:
        return "なし"
    return "カウンター" if st * d > 0 else "曲がる向き"


def find_drifts(rows):
    drifts, i, n = [], 0, len(rows)
    while i < n:
        r = rows[i]
        if abs(r["drift"] or 0) >= DRIFT_START_DEG and (r["kmh"] or 0) >= DRIFT_MIN_KMH:
            start = i
            j, below_since = i, None
            while j < n:
                rj = rows[j]
                shallow = abs(rj["drift"] or 0) < DRIFT_END_DEG or (rj["kmh"] or 0) < DRIFT_MIN_KMH
                if rj["ev"] and "reset" in rj["ev"]:
                    break
                if shallow:
                    if below_since is None:
                        below_since = rj["t"]
                    elif rj["t"] - below_since >= DRIFT_END_HOLD:
                        break
                else:
                    below_since = None
                j += 1
            end = min(j, n - 1)
            if rows[end]["t"] - rows[start]["t"] >= DRIFT_MIN_SEC:
                drifts.append((start, end))
            i = j + 1
        else:
            i += 1
    return drifts


def rows_between(rows, t0, t1):
    return [r for r in rows if t0 <= r["t"] <= t1]


def share(rows, pred):
    return 100.0 * sum(1 for r in rows if pred(r)) / len(rows) if rows else 0.0


def entry_cause(rows, start):
    before = rows_between(rows, rows[start]["t"] - 1.0, rows[start]["t"])
    if any((r["dstart"] or 0) > 0 for r in before):
        return "ドリフト補助のサイドブレーキ"
    if any((r["in_hb"] or 0) > 0.5 for r in before):
        return "サイドブレーキ"
    if any((r["in_brk"] or 0) > 0.1 for r in before):
        return "ブレーキのあと"
    if any((r["in_thr"] or 0) > 0.1 for r in before):
        return "アクセル"
    return "そのほか"


def end_cause(rows, start, end):
    seg = rows[start:end + 1]
    t_end = rows[end]["t"]
    after = rows_between(rows, t_end, t_end + 1.0)
    if max(abs(r["drift"] or 0) for r in seg) >= SPIN_DEG:
        return "スピン"
    if any(r["ev"] and "reset" in r["ev"] for r in seg + after):
        return "リセット"
    if any((r["hit"] or 0) > 0 for r in seg + rows_between(rows, t_end, t_end + 0.3)):
        return "壁にぶつかった"
    last = rows_between(rows, t_end - 0.6, t_end - 0.1) or seg[-3:]
    if (rows[end]["kmh"] or 0) < DRIFT_MIN_KMH:
        return "速さが落ちきった"
    if share(last, lambda r: (r["in_brk"] or 0) > 0.1) > 50:
        return "ブレーキ"
    if share(last, lambda r: key_role(r) == "カウンター") > 50:
        return "カウンターのキー"
    if share(last, lambda r: (r["in_thr"] or 0) < 0.1) > 50:
        return "アクセルを離した"
    if sum((r["guard"] or 0) for r in last) / len(last) > 0.3:
        return "スピン抑制がアクセルを絞った"
    return "自然に戻った（アクセルを踏んだまま）"


def fmt(v, f="{:.0f}"):
    return "-" if v is None else f.format(v)


def timeline(rows, t0, t1, step=0.2):
    print(f"    {'時刻':>6} {'速さ':>5} {'ギア':>3} {'回転':>5} {'キー':<5} {'前輪':>5} {'角度':>5} {'抑制':>4} {'空転':>5}  出来事")
    next_t = t0
    for r in rows_between(rows, t0, t1):
        if r["t"] + 1e-6 < next_t and not r["ev"] and not r["mark"] and not (r["hit"] or 0):
            continue
        next_t = r["t"] + step
        extra = []
        if r["mark"]:
            extra.append(f"★印{int(r['mark'])}")
        if r["ev"]:
            extra.append(r["ev"])
        if (r["hit"] or 0) > 0:
            extra.append(f"壁{r['hit']:.0f}")
        if (r["dstart"] or 0) > 0:
            extra.append("補助のサイド")
        print(f"    {r['t']:6.2f} {fmt(r['kmh']):>5} {fmt(r['gear']):>3} {fmt(r['rpm']):>5} {keys_text(r):<5} "
              f"{fmt(r['steer_deg']):>5} {fmt(r['drift']):>5} {fmt(r['guard'], '{:.2f}'):>4} {fmt(r['spin_r'], '{:.2f}'):>5}  {' '.join(extra)}")


def tire_warning(rows):
    """
    タイヤの状態を最初に確かめる。すり減ったタイヤ・グリップの落ちた状態（雨・熱ダレ）で走った記録は、
    挙動の調整の材料にならない（2026-12-02、後輪を使い切ったまま走った記録を、はじめは見落とした）。
    wear_r = 後輪の摩耗 [%]（0=新品・100=使い切り）、lowgrip = 後輪のグリップの落ち具合（0=いつもどおり）。
    """
    wear = [r["wear_r"] for r in rows if r["wear_r"] is not None]
    low = [r["lowgrip"] for r in rows if r["lowgrip"] is not None and (r["kmh"] or 0) > 20]
    temp = [r["temp_r"] for r in rows if r["temp_r"] is not None]
    if not wear:
        return
    print(f"  後輪のタイヤ: 摩耗 {min(wear):.0f}〜{max(wear):.0f}%"
          + (f" / 温度 {min(temp):.0f}〜{max(temp):.0f}℃" if temp else "")
          + (f" / グリップの落ち具合 平均 {sum(low) / len(low):.2f}" if low else ""))
    worn = share(rows, lambda r: (r["wear_r"] or 0) >= TIRE_WORN_PCT)
    paused = share([r for r in rows if (r["kmh"] or 0) > 20], lambda r: (r["lowgrip"] or 0) >= LOWGRIP_PAUSE)
    if worn > 0:
        print(f"  ！！ 後輪が {TIRE_WORN_PCT:.0f}% 以上すり減っていた時間 {worn:.0f}%。"
              "すり減ったタイヤはずっと滑りやすい（使い切るとグリップが新品の 65%）。"
              "挙動の調整の材料にする前に、新品のタイヤで走った記録と比べること")
    if paused > 0:
        print(f"  ！！ 後輪のグリップが落ちて、ドリフト補助がお休みしていた時間 {paused:.0f}%（この間は補助の入・切で差が出ない）")


def summarize(path, at=None):
    notes, rows = load(path)
    if not rows:
        print("記録が空です")
        return
    print(f"== {os.path.basename(path)}")
    for n in notes:
        # 列の説明（「列:」とその続きの行）は出さない
        if n.strip().startswith("列") or n.startswith("    "):
            continue
        print("  " + n.strip())

    if at is not None:
        print(f"\n  {at:.1f} 秒の前後（キー: ←→=ハンドル ↑=アクセル ↓=ブレーキ S=サイドブレーキ）")
        timeline(rows, at - 4.0, at + 2.0)
        return

    dt = rows[1]["t"] - rows[0]["t"] if len(rows) > 1 else 0.02
    distance = sum((r["kmh"] or 0) / 3.6 for r in rows) * dt
    marks = [r for r in rows if r["mark"]]
    resets = [r for r in rows if r["ev"] and "reset" in r["ev"]]
    hits = [r for r in rows if (r["hit"] or 0) > 0]
    print(f"  走った時間 {rows[-1]['t']:.0f} 秒 / 距離 {distance / 1000:.2f} km / 最高 {max(r['kmh'] or 0 for r in rows):.0f} km/h"
          f" / 壁 {len(hits)} 回 / リセット {len(resets)} 回 / 印 {len(marks)} 個")
    print(f"  ドリフト補助が入っていた時間 {share(rows, lambda r: (r['dassist'] or 0) > 0):.0f}%"
          f" / キーボード {share(rows, lambda r: r['dev'] == 'K'):.0f}%")
    tire_warning(rows)

    drifts = find_drifts(rows)
    print(f"\n  ドリフト {len(drifts)} 回（角度 {DRIFT_START_DEG:.0f}° 以上・{DRIFT_MIN_KMH:.0f} km/h 以上を {DRIFT_MIN_SEC} 秒以上）")
    if drifts:
        print(f"    {'#':>3} {'開始':>6} {'長さ':>5} {'最大':>4} {'平均':>4} {'速さ':>9} {'向き':<2} {'コース':>6}"
              f"  {'カウンター':>5} {'曲がる向き':>5} {'キーなし':>4} {'↑':>4}  きっかけ → 終わり方")
    all_seg = []
    for k, (s, e) in enumerate(drifts, 1):
        seg = rows[s:e + 1]
        all_seg += seg
        angles = [abs(r["drift"] or 0) for r in seg]
        side = "左" if (rows[s]["drift"] or 0) > 0 else "右"
        track = fmt(rows[s]["track_d"])
        print(f"    {k:>3} {rows[s]['t']:6.1f} {rows[e]['t'] - rows[s]['t']:5.1f} {max(angles):4.0f} {sum(angles) / len(angles):4.0f}"
              f" {rows[s]['kmh']:4.0f}→{rows[e]['kmh']:<4.0f} {side:<2} {track:>6}"
              f"  {share(seg, lambda r: key_role(r) == 'カウンター'):5.0f}% {share(seg, lambda r: key_role(r) == '曲がる向き'):5.0f}%"
              f" {share(seg, lambda r: key_role(r) == 'なし'):4.0f}% {share(seg, lambda r: (r['in_thr'] or 0) > 0.1):4.0f}%"
              f"  {entry_cause(rows, s)} → {end_cause(rows, s, e)}")
    if drifts:
        lengths = [rows[e]["t"] - rows[s]["t"] for s, e in drifts]
        ends = {}
        for s, e in drifts:
            c = end_cause(rows, s, e)
            ends[c] = ends.get(c, 0) + 1
        print(f"\n  ドリフトの長さ: 平均 {sum(lengths) / len(lengths):.1f} 秒 / いちばん長い {max(lengths):.1f} 秒")
        print("  終わり方: " + " / ".join(f"{c} {n} 回" for c, n in sorted(ends.items(), key=lambda x: -x[1])))
        print(f"  ドリフト中の←→: カウンター {share(all_seg, lambda r: key_role(r) == 'カウンター'):.0f}%"
              f" / 曲がる向き {share(all_seg, lambda r: key_role(r) == '曲がる向き'):.0f}%"
              f" / 押していない {share(all_seg, lambda r: key_role(r) == 'なし'):.0f}%"
              f" / ↑を押している {share(all_seg, lambda r: (r['in_thr'] or 0) > 0.1):.0f}%"
              f" / スピン抑制の平均 {sum((r['guard'] or 0) for r in all_seg) / len(all_seg):.2f}")

    for m in marks:
        print(f"\n  ★ 印 {int(m['mark'])}（{m['t']:.1f} 秒、コース {fmt(m['track_d'])} m）の前 4 秒〜後 1 秒"
              "（キー: ←→=ハンドル ↑=アクセル ↓=ブレーキ S=サイドブレーキ）")
        timeline(rows, m["t"] - 4.0, m["t"] + 1.0)


def resolve(name):
    if os.path.exists(name):
        return name
    p = os.path.join(DEFAULT_FOLDER, name)
    if os.path.exists(p):
        return p
    sys.exit(f"見つかりません: {name}")


def main():
    ap = argparse.ArgumentParser(description="走りの記録をまとめる")
    ap.add_argument("file", nargs="?", help="記録のファイル（省略するといちばん新しいもの）")
    ap.add_argument("--list", action="store_true", help="記録の一覧を出す")
    ap.add_argument("--at", type=float, help="この時刻 [秒] の前後の経過を細かく出す")
    ap.add_argument("--folder", default=DEFAULT_FOLDER, help="記録のフォルダ")
    a = ap.parse_args()

    if a.list or not a.file:
        if not os.path.isdir(a.folder):
            sys.exit(f"記録のフォルダがありません: {a.folder}")
        files = sorted(f for f in os.listdir(a.folder) if f.endswith(".csv"))
        if not files:
            sys.exit("記録がありません")
        if a.list:
            for f in files:
                size = os.path.getsize(os.path.join(a.folder, f)) / 1024
                print(f"  {f}  {size:.0f} KB")
            return
        a.file = os.path.join(a.folder, files[-1])
    summarize(resolve(a.file), a.at)


if __name__ == "__main__":
    main()
