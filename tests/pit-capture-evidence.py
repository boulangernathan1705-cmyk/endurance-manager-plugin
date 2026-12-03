#!/usr/bin/env python3
"""Offline evidence extraction, never geometry validation or catalogue creation.
Input: PitCapture format 1 *.jsonl.gz. Output: JSONL windows around continuous
limiter transitions and map evidence. No network, no modification of inputs.
"""
import argparse
import collections
import gzip
import json
import math
from pathlib import Path

FIELDS = ["slot","class","control","lap","lapDist","x","y","z","speedKmh",
          "inPits","pitState","garage","finish","sector"]

def family(name):
    n = str(name).upper()
    if any(x in n for x in ("HYPER", "LMH", "LMDH")): return "Hypercar"
    if "LMP2" in n: return "LMP2"
    if "LMP3" in n: return "LMP3"
    if "GTE" in n or "GT3" in n: return "GT"
    return None

def valid(c):
    return (isinstance(c, list) and len(c) == len(FIELDS)
            and family(c[1]) is not None and c[2] in (0,1,2)
            and not c[11] and c[12] == 0
            and all(isinstance(c[i], (int,float)) and math.isfinite(c[i]) for i in (4,5,6,7,8)))

def continuous(a,b,dt):
    if not (0 < dt <= .5) or a[1] != b[1] or a[2] != b[2]: return False
    return math.dist(a[5:8],b[5:8]) <= 140*dt+8

def extract(lines, emit, stats, window=8):
    header = None
    ctx = None
    histories = {}
    pending = {}
    last = None
    def flush(slot):
        for event in pending.pop(slot, []):
            if event["beforeComplete"] and event["samples"][-1][0] >= event["et"] + window - .5:
                event["complete"] = True
            else:
                event["complete"] = False
            emit(event)
            stats["complete" if event["complete"] else "incomplete"] += 1
    def reset():
        for slot in list(pending): flush(slot)
        histories.clear()
    for line in lines:
        try:
            row = json.loads(line)
        except (ValueError, UnicodeError):
            stats["invalidRows"] += 1
            reset(); last = None
            continue
        if not isinstance(row, dict):
            stats["invalidRows"] += 1
            reset(); last = None
            continue
        kind = row.get("kind")
        if kind == "header":
            if header is not None or row.get("format") != 1 or row.get("fields") != FIELDS:
                raise ValueError("Format de capture non reconnu")
            header = row
            continue
        if header is None: raise ValueError("En-tête absent")
        if kind == "map":
            emit({"kind":"mapEvidence","capture":header.get("capture"),"track":row.get("track"),
                  "length":row.get("length"),"points":row.get("points",[])})
            stats["maps"] += 1
            continue
        if kind != "frame": continue
        newctx = (row.get("track"),row.get("length"),row.get("session"),row.get("epoch"))
        et = row.get("et")
        if not isinstance(et,(int,float)) or not math.isfinite(et):
            reset(); last=None; continue
        if newctx != ctx or last is None or not 0 < et-last <= .5:
            reset()
        ctx=newctx
        active=set()
        for c in row.get("cars",[]):
            if not valid(c): continue
            slot=c[0]
            if slot in active: continue
            active.add(slot)
            hist=histories.setdefault(slot,collections.deque())
            if hist and not continuous(hist[-1][1],c,et-hist[-1][0]):
                flush(slot); hist.clear()
            for event in pending.get(slot,[])[:]:
                event["samples"].append([et,c])
                if et >= event["et"]+window:
                    event["complete"]=event["beforeComplete"]
                    emit(event)
                    stats["complete" if event["complete"] else "incomplete"]+=1
                    pending[slot].remove(event)
            if hist and bool(hist[-1][1][9]) != bool(c[9]) and math.dist(hist[-1][1][5:8],c[5:8])>.1:
                event={"kind":"limiterEvidence","capture":header.get("capture"),"track":ctx[0],"length":ctx[1],
                       "session":ctx[2],"epoch":ctx[3],"slot":slot,"family":family(c[1]),"class":c[1],
                       "control":c[2],"direction":"entry" if c[9] else "exit","et":et,
                       "beforeComplete":hist[0][0]<=et-window+.5,"samples":list(hist)+[[et,c]]}
                pending.setdefault(slot,[]).append(event)
                stats[event["direction"]]+=1
            hist.append([et,c])
            while hist and et-hist[0][0]>window: hist.popleft()
        for slot in list(histories):
            if slot not in active:
                flush(slot); del histories[slot]
        last=et
    reset()

def self_test():
    header={"kind":"header","format":1,"fields":FIELDS,"capture":"test"}
    rows=[header]
    for i in range(101):
        t=i/5
        c=[1,"LMP2",2,1,t*20,t*20,0,0,72,8<=t<12,2 if t>=7 else 0,False,0,1]
        rows.append({"kind":"frame","track":"test","length":7000,"session":1,"epoch":1,"et":t,"cars":[c]})
    found=[]; stats=collections.Counter()
    extract(map(json.dumps,rows),found.append,stats,window=4)
    assert stats["entry"]==1 and stats["exit"]==1 and stats["complete"]==2,stats
    assert all(x["complete"] for x in found)
    # Discontinuity must not produce a transition.
    found=[]; stats=collections.Counter()
    extract(map(json.dumps,[header,rows[1],rows[50]]),found.append,stats,window=4)
    assert not found
    print("OK capture evidence")

def main():
    p=argparse.ArgumentParser(description=__doc__)
    p.add_argument("captures",nargs="*",type=Path)
    p.add_argument("--out",type=Path)
    p.add_argument("--self-test",action="store_true")
    args=p.parse_args()
    if args.self_test: self_test(); return
    if not args.captures or not args.out: p.error("captures et --out requis")
    if args.out.exists(): p.error("Sortie déjà existante")
    stats=collections.Counter()
    with args.out.open("x",encoding="utf-8") as out:
        for path in args.captures:
            with gzip.open(path,"rt",encoding="utf-8") as src:
                extract(src,lambda row:out.write(json.dumps(row,ensure_ascii=False)+"\n"),stats)
    print(json.dumps({"evidenceOnly":True,**stats},ensure_ascii=False))

if __name__=="__main__": main()
