import json
import logging
import os
from pathlib import Path
import struct
import subprocess as sp
import threading
import time
import tempfile

HEADER = struct.Struct("<IIQqII")
RATE, CHANNELS, BLOCK = 44100, 2, 882
NEEDED = {"radio", "npc", "music", "police_unified"}
NO_WINDOW = getattr(sp, "CREATE_NO_WINDOW", 0)
QPC = lambda: time.perf_counter_ns() // 1000

def frame(kind, epoch=1, pts=0, payload=b""):
    if len(payload) > 16384:
        raise ValueError("invalid audio payload length")
    return HEADER.pack(0x52534156, kind, epoch, pts, len(payload), 0) + payload

def config(epoch=1, offset_ms=500):
    return frame(1, epoch, payload=json.dumps(dict(protocol=2, sample_rate=RATE,
        channels=CHANNELS, channel_mask=3, sample_format="f32le", offset_ms=offset_ms)).encode())

def sensitivity_manifest(root):
    # Same directory preserves the resource manifest's relative library paths.
    try:
        source=root/"resources.json"
        raw=json.loads(source.read_text(encoding="utf-8-sig"))
        rows=raw.get("resources",[])
        if not isinstance(rows,list) or not NEEDED.issubset({v.get("id") for v in rows}):
            return None
        for entry in rows:
            if entry.get("id") not in NEEDED or entry.get("backend") not in ("compact","police_unified"):
                continue
            cfg=entry.setdefault("config",{})
            if not isinstance(cfg,dict):
                return None
            for k,v in dict(min_votes=8,silence_db=-68,confirm=2).items():
                if k not in cfg or isinstance(cfg[k],(float,int)):
                    cfg[k]=v
        fd,path=tempfile.mkstemp(prefix=".toolbox-sensitive-",suffix=".json",dir=root)
        with os.fdopen(fd,"w",encoding="utf-8") as stream:
            json.dump(raw,stream,ensure_ascii=False)
        return Path(path)
    except (OSError,ValueError,AttributeError,TypeError):
        logging.warning("Classic sensitivity profile unavailable; original manifest stays in use.")
        return None

def argv(root,manifest=None):
    return [str(root/"runtime/python.exe"), "-B", "-m", "gamesub", "--resources",
            str(manifest or (root/"resources.toolbox-classic-sensitive.json" if (root/"resources.toolbox-classic-sensitive.json").is_file() else root/"resources.json")), "--language", "zh-Hans", "veyra-worker"]

def settings():
    env = dict(os.environ, GAMESUB_OBS_PORT="0", PYTHONIOENCODING="utf-8",
               OMP_NUM_THREADS="1", OPENBLAS_NUM_THREADS="1", MKL_NUM_THREADS="1",
               NUMBA_NUM_THREADS="2")
    return env

def bilingual(translation, source):
    zh=" ".join(str(translation or "").split())[:220]
    original=" ".join(str(source or "").split())[:200]
    return "\n".join(x for x in (zh, original if original!=zh else "") if x)


class CaptionDisplay:
    # Keep recognition and UI threads separate; each lane has a bounded queue.
    def __init__(self):
        self.epoch = 1
        self.lock = threading.Lock()
        self.music_line = None
        self.police_lines = []
        self.police_seen = {}
        self.lanes = {name: {"current": None, "queue": [], "last": None}
                      for name in ("radio", "npc")}

    @staticmethod
    def fresh(item, now):
        return isinstance(item, dict) and isinstance(item.get("valid_until_us"), int) and now < item["valid_until_us"]

    @staticmethod
    def duration_us(text):
        count = sum(not c.isspace() for c in text)
        return int(max(2.5, min(7.0, 1.5 + count * 0.13)) * 1_000_000)

    def enqueue(self, lane, text, key, now, natural_end):
        text = "\n".join(" ".join(line.split()) for line in str(text).splitlines())[:430]
        if not text:
            return
        state = self.lanes[lane]
        key = (key, text)
        if key == state["last"]:
            # A confirmed longer end may extend, but never shorten, the line.
            cur = state["current"]
            if cur and cur["key"] == key:
                cur["until"] = max(cur["until"], min(natural_end, cur["start"] + 12_000_000))
            return
        state["last"] = key
        state["queue"].append({"text": text, "key": key, "received": now, "natural_end": natural_end})
        if state["current"]:
            state["current"]["until"] = min(state["current"]["until"], max(now, state["current"]["start"] + 1_250_000))
        # Bound the backlog so captions do not fall indefinitely behind speech.
        if len(state["queue"]) > 4:
            state["queue"].pop(0)

    def add_police(self, caption, text, now):
        # Keep separate reading windows for already recognized calls. Retain
        # the occurrence identity briefly even if a newer row displaces it.
        text = "\n".join(" ".join(line.split()) for line in str(text).splitlines())[:430]
        if not text:
            return
        fingerprint = (str(caption.get("audio_id") or ""), text,
                       caption.get("cue_start_seconds"), caption.get("cue_end_seconds"))
        identity = str(caption.get("presentation_id") or "")
        acoustic_start = caption.get("police_started_us")
        acoustic_start = acoustic_start if isinstance(acoustic_start, int) else None
        self.police_seen = {k: v for k, v in self.police_seen.items() if now < v[2]}
        for old_identity, (anchor, received, _) in self.police_seen.items():
            if old_identity[0] != fingerprint:
                continue
            if anchor is not None and acoustic_start is not None:
                if abs(anchor - acoustic_start) < 160_000:
                    return
                continue  # A distinct acoustic start is a genuine replay.
            if (identity and old_identity[1] == identity) or now - received < 350_000:
                return
        mark = acoustic_start if acoustic_start is not None else now
        end = max(now + self.duration_us(text),
                  min(caption["valid_until_us"], now + 12_000_000))
        self.police_seen[(fingerprint, identity, mark)] = (acoustic_start, now, end)
        rows = [x for x in self.police_lines if now < x[1]]
        rows.append((mark, end, text))
        self.police_lines = sorted(rows, key=lambda x: x[0], reverse=True)[:3]

    def receive(self, data):
        if data.get("epoch") != self.epoch:
            return
        now = QPC()
        with self.lock:
            if data.get("event") == "caption":
                if data.get("reason") in ("gap", "reset", "stale_pcm", "audio_format", "eof", "quit"):
                    self.music_line = None
                    if data.get("reason") != "gap":
                        self.police_lines.clear()
                        self.police_seen.clear()
                    for state in self.lanes.values():
                        state["queue"] = []
                        if data.get("reason") in ("reset", "audio_format", "eof", "quit"):
                            state.update(current=None, last=None)
                    return
                channels = data.get("channels") if "channels" in data else [data]
                for c in channels or []:
                    if not self.fresh(c, now):
                        continue
                    kind = str(c.get("channel") or c.get("source_kind") or "radio").lower()
                    lane = "police" if "police" in kind else "npc" if "npc" in kind else "radio"
                    text = bilingual(c.get("translated_text") or c.get("translation"), c.get("source_text") or c.get("source"))
                    key = (kind, c.get("presentation_id"), c.get("audio_id"), c.get("cue_start_seconds"))
                    if lane == "police":
                        self.add_police(c, text, now)
                    else:
                        self.enqueue(lane, text, key, now, c["valid_until_us"])
            elif data.get("event") == "music":
                # The worker publishes the current timed cue, not a speech
                # queue. A later lyric supersedes the previous one immediately.
                self.music_line = None
                song = data.get("music")
                if self.fresh(song, now):
                    for cue in song.get("cues", []):
                        if cue.get("index") == song.get("current_index", -1):
                            text = bilingual(cue.get("translation"),cue.get("original"))
                            if text:
                                current_rows=set(text.splitlines())
                                by_index={x["index"]:x for x in song.get("cues",[]) if isinstance(x.get("index"),int)}
                                context=""
                                index=cue["index"]-1
                                while index in by_index:
                                    previous=by_index[index]
                                    prev_text=bilingual(previous.get("translation"),previous.get("original"))
                                    if not prev_text:
                                        break
                                    # Keep one visible cue across a contiguous repeated lyric.
                                    if not current_rows.intersection(prev_text.splitlines()):
                                        context=prev_text.splitlines()[0][:95]
                                        break
                                    index-=1
                                self.music_line = ("\n".join(filter(None,(("上句："+context) if context else "",text))), song["valid_until_us"])
                            break

    def snapshot(self, now=None):
        now = QPC() if now is None else now
        result = {}
        with self.lock:
            for lane, state in self.lanes.items():
                current = state["current"]
                if current and now >= current["until"]:
                    state["current"] = current = None
                while current is None and state["queue"]:
                    item = state["queue"].pop(0)
                    if now - item["received"] > 3_000_000:
                        continue
                    item["start"] = now
                    item["until"] = max(now + self.duration_us(item["text"]),
                                        min(item["natural_end"], now + 12_000_000))
                    state["current"] = current = item
                result[lane] = current["text"] if current else ""
            if self.music_line and now < self.music_line[1]:
                result["radio"] = "\n".join(filter(None, (self.music_line[0], result["radio"])))
            self.police_lines = [x for x in self.police_lines if now < x[1]]
            result["police"] = "\n".join(x[2] for x in self.police_lines)
        return result

def end(p):
    if p is None:
        return
    try:
        if p.poll() is None:
            p.terminate()
        p.wait(timeout=2)
    except sp.TimeoutExpired:
        p.kill()
        p.wait(timeout=2)
    finally:
        for s in (p.stdin,p.stdout):
            if s:
                s.close()

def capture_new(pid, enabled, stop, state, overlay_dir, engine_dir):
    if not (engine_dir/"prepare-ready.txt").is_file():
        return False
    from array import array
    worker = cap = reader = None
    ready = threading.Event()
    done = threading.Event()
    healthy = threading.Event()
    display = CaptionDisplay()
    epoch = 1
    manifest=None
    try:
        manifest=sensitivity_manifest(engine_dir) if not (engine_dir/"resources.toolbox-classic-sensitive.json").is_file() else None
        with (overlay_dir/"gamesub-r2-worker.log").open("ab") as err:
            worker = sp.Popen(argv(engine_dir,manifest), stdin=sp.PIPE, stdout=sp.PIPE, stderr=err,
                              bufsize=0, env=settings(), cwd=engine_dir, creationflags=NO_WINDOW)
            state["worker"] = worker
            def recv():
                counts = {"radio": 0, "npc": 0, "police": 0, "music": 0}
                seen = set()
                last_log = time.monotonic()
                try:
                    for raw in worker.stdout:
                        data = json.loads(raw.decode("utf-8"))
                        ev = data.get("event")
                        if ev == "caption" and data.get("epoch") == epoch:
                            for channel in data.get("channels", []):
                                kind = str(channel.get("channel", ""))
                                lane = "police" if "police" in kind else "npc" if "npc" in kind else "radio"
                                key = (kind, channel.get("presentation_id"), channel.get("audio_id"),
                                       channel.get("cue_start_seconds"))
                                if key not in seen:
                                    seen.add(key)
                                    counts[lane] += 1
                                    if len(seen) > 10000:
                                        seen.clear()
                        elif ev == "music" and data.get("music"):
                            counts["music"] += 1
                        if time.monotonic() - last_log >= 30:
                            logging.info("Caption channel events (cumulative): %s", counts)
                            last_log = time.monotonic()
                        if ev == "ready" and NEEDED <= set(data.get("channels",[])):
                            ready.set()
                        if ev == "resource_status":
                            if data.get("issues"):
                                logging.warning("GameSub r2 resource status: %s", data["issues"])
                                done.set()
                            if data.get("loaded")==len(NEEDED) and not data.get("issues"):
                                healthy.set()
                        if ev == "error":
                            logging.warning("GameSub r2 worker: %s", data.get("message"))
                            done.set()
                        display.receive(data)
                except (ValueError, OSError):
                    logging.exception("GameSub r2 event reader failed")
                finally:
                    logging.info("Caption channel events (final): %s", counts)
                    done.set()
            reader = threading.Thread(target=recv,daemon=True)
            reader.start()
            deadline = time.monotonic()+75
            while not (ready.is_set() and healthy.is_set()):
                if stop.wait(.08) or done.is_set() or time.monotonic()>deadline:
                    return False
            if not enabled.is_set():
                return False
            def write(blob):
                view=memoryview(blob)
                while view:
                    n=worker.stdin.write(view)
                    if not n: raise BrokenPipeError("GameSub input closed")
                    view=view[n:]
            from caption_layout import read as read_layout
            offset = read_layout(overlay_dir)["offset_ms"]
            write(config(epoch, offset))
            next_settings_check = time.monotonic() + 1
            with (overlay_dir/"gamesub-r2-audio.log").open("ab") as capture_err:
                cap = sp.Popen([str(overlay_dir/"loopback.exe"), str(pid)],
                               stdout=sp.PIPE, stderr=capture_err, creationflags=NO_WINDOW)
                state["capture"] = cap
                state["display"] = display
                logging.info("Classic GameSub %s ready: radio, music, NPC, police (PID %s)",engine_dir.name,pid)
                next_pts = None
                while not (stop.is_set() or done.is_set()):
                    pcm=cap.stdout.read(BLOCK*CHANNELS*2)
                    if len(pcm)!=BLOCK*CHANNELS*2 or not enabled.is_set():
                        break
                    if time.monotonic() >= next_settings_check:
                        new_offset = read_layout(overlay_dir)["offset_ms"]
                        if new_offset != offset:
                            offset = new_offset
                            write(config(epoch, offset))
                        next_settings_check = time.monotonic() + 1
                    now=QPC()-20000
                    if next_pts is None:
                        next_pts=now
                    elif abs(now-next_pts)>90000:
                        write(frame(5,epoch))
                        next_pts=now
                    floats=array("f",(x/32768.0 for x in array("h",pcm)))
                    write(frame(3,epoch,next_pts,floats.tobytes()))
                    next_pts+=20000
            return stop.is_set()
    except Exception:
        logging.exception("GameSub r2 stopped; use legacy captions")
        return False
    finally:
        state.pop("display",None)
        state.pop("capture",None)
        state.pop("worker",None)
        end(cap)
        if worker is not None:
            try:
                worker.stdin.close()
            except OSError:
                pass
        if reader is not None:
            reader.join(.5)
        end(worker)
        if manifest is not None:
            try: manifest.unlink(missing_ok=True)
            except OSError: logging.warning("Could not remove temporary recognizer profile.")
