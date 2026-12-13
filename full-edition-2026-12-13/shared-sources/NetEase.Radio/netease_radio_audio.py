"""Pause only a NetEase SMTC session that the selected station appears to have started."""
import logging
import os
import json
import subprocess
import time
from pathlib import Path
from concurrent.futures import ThreadPoolExecutor


class Ledger:
    def __init__(self):
        self.last_off = None
        self.active = False
        self.candidate = None
        self.owned = None
        self.left = None

    def observe(self, now, selected, sample):
        # Do not guess a radio departure from a missing/invalid station sample.
        if selected is None:
            self.left = None
            return None
        valid = sample and sample[0] and sample[1] in ('Paused','Stopped','Playing')
        if self.owned and valid and sample[0] != self.owned:
            self.owned = None
        if selected:
            self.left = None
            if not self.active:
                self.active = True
                old = self.last_off
                self.last_off = None
                self.candidate = (old[1], now + 3) if (
                    old and now - old[0] < 2 and old[2] in ('Paused','Stopped')
                ) else None
            if self.candidate:
                source, deadline = self.candidate
                if now > deadline:
                    self.candidate = None
                elif valid and sample[0] == source and sample[1] == 'Playing':
                    self.owned, self.candidate = source, None
            return None
        if valid:
            self.last_off = (now, *sample)
        if not self.active:
            return None
        if self.left is None:
            self.left = now
            return None
        if now - self.left < .35:
            return None
        self.active = False
        self.candidate = None
        target, self.owned = self.owned, None
        return target if valid and sample == (target, 'Playing') else None


class Media:
    def __init__(self, helper):
        ps = Path(os.environ['SystemRoot'])/'System32/WindowsPowerShell/v1.0/powershell.exe'
        env = dict(os.environ, PSModulePath=str(ps.parent/'Modules')+';'+str(Path(os.environ['ProgramFiles'])/'WindowsPowerShell/Modules'))
        self.p = subprocess.Popen([str(ps),'-NoProfile','-NonInteractive','-ExecutionPolicy','RemoteSigned','-File',str(helper)],
                                  stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=subprocess.DEVNULL,env=env,
                                  text=True,encoding='utf-8',errors='replace',creationflags=subprocess.CREATE_NO_WINDOW)
        self.pool = ThreadPoolExecutor(max_workers=1)
        self.pending = None
        self.guard = Ledger()
        self.next = 0.

    def req(self, command):
        if self.p.poll() is not None:
            return {}
        try:
            self.p.stdin.write(command+'\n'); self.p.stdin.flush()
            return json.loads(self.p.stdout.readline())
        except (OSError, ValueError):
            return {}

    def tick(self, now, selected):
        if self.pending:
            if not self.pending.done():
                return
            response = self.pending.result()
            self.pending = None
            if response.get('paused'):
                logging.info('Game-owned NetEase audio paused on leaving station')
            if selected != self.requested:
                # Never attribute a sample requested in a different station state.
                response = {}
            sample = response.get('source'), response.get('status')
            target = self.guard.observe(now, selected, sample)
            if target:
                self.requested = selected
                self.pending = self.pool.submit(self.req,'pause '+target)
                return
        if now >= self.next:
            self.next = now + .20
            self.requested = selected
            self.pending = self.pool.submit(self.req,'state')

    def close(self, pause_on_exit=False):
        try:
            if self.pending:
                self.pending.result(timeout=1.7)
            if pause_on_exit and self.guard.owned:
                response = self.pool.submit(self.req,'pause '+self.guard.owned).result(timeout=1.7)
                if response.get('paused'):
                    logging.info('Game-owned NetEase audio paused on game exit')
        except Exception:
            logging.warning('NetEase audio control unavailable at exit')
        finally:
            if self.p.poll() is None:
                self.p.terminate()
            self.pool.shutdown(wait=False, cancel_futures=True)