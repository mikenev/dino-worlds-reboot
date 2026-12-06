"""M4 battle mix check (analysis + rendered clips, not a human listen).

Renders a battle segment the way GameController mixes it: battle_loop bed at BattleMusicVolume, every one-shot at its
in-game volume, per-clip minGap throttles, all times MasterVolume, driven by a real sim event timeline
(tick type sub lines, 10 ticks/s). Then measures short-term (400 ms) levels of the peck hit and hedge crunch against
the bed, as plain RMS and as K-weighted LUFS (ITU-R BS.1770 filter), and the 4x-oversampled true peak.

usage: battle_mix.py <events.txt> <out_prefix> [--audio DIR] [--bed-vol 0.25] [--hedge-train START] [--m3-volumes]
"""
import argparse, json, os, subprocess, sys
import numpy as np
from scipy.signal import lfilter, resample_poly

SR = 44100
HERE = os.path.dirname(os.path.abspath(__file__))
MASTER = 0.9

def load(path, ch=1):
    raw = subprocess.run(['ffmpeg', '-v', 'quiet', '-i', path, '-f', 'f32le', '-ac', str(ch), '-ar', str(SR), '-'],
                         capture_output=True, check=True).stdout
    return np.frombuffer(raw, dtype=np.float32).astype(np.float64)

def biquad(kind, fc, q, gain_db=0.0):
    a = 10 ** (gain_db / 40); w = 2 * np.pi * fc / SR; c = np.cos(w); al = np.sin(w) / (2 * q)
    if kind == 'shelf':
        b0 = a * ((a + 1) + (a - 1) * c + 2 * np.sqrt(a) * al); b1 = -2 * a * ((a - 1) + (a + 1) * c)
        b2 = a * ((a + 1) + (a - 1) * c - 2 * np.sqrt(a) * al); a0 = (a + 1) - (a - 1) * c + 2 * np.sqrt(a) * al
        a1 = 2 * ((a - 1) - (a + 1) * c); a2 = (a + 1) - (a - 1) * c - 2 * np.sqrt(a) * al
    else:  # high-pass
        b0 = (1 + c) / 2; b1 = -(1 + c); b2 = (1 + c) / 2; a0 = 1 + al; a1 = -2 * c; a2 = 1 - al
    return np.array([b0, b1, b2]) / a0, np.array([a0, a1, a2]) / a0

def kweight(x):
    b, a = biquad('shelf', 1681.974450955533, 0.7071752369554196, 3.999843853973347); x = lfilter(b, a, x)
    b, a = biquad('hp', 38.13547087602444, 0.5003270373238773); return lfilter(b, a, x)

def db(p): return 10 * np.log10(max(p, 1e-12))

def short_term(x, start, w=int(0.4 * SR)):
    seg = x[start:start + w]; return db(np.mean(seg ** 2)) if len(seg) else -120.0

def true_peak(x): return 20 * np.log10(max(np.max(np.abs(resample_poly(x, 4, 1))), 1e-9))

# in-game volumes / gaps, from GameController.ConsumeEvents (vol before MasterVolume)
VOL = dict(peck_shot=0.7, peck_hit=1.0, hedge=1.0, fan=0.75, boulder_shot=0.7, boulder_hit=0.8)  # M4 values; --m3-volumes for the old ones
M3_VOL = dict(peck_shot=1.0, peck_hit=1.0, hedge=1.0, fan=0.9, boulder_shot=0.8, boulder_hit=0.9)
CLIP = dict(peck_shot='peck_tower_shot.ogg', peck_hit='tower_peck.ogg', hedge='spike_hedge_crunch.ogg',
            fan='fan_spitter_shot.ogg', boulder_shot='boulder_nest_shot.ogg', boulder_hit='boulder_nest_impact.ogg',
            raptor='raptor_chirp.ogg', ankylo='ankylosaurus_call.ogg', dilo='dilophosaurus_call.ogg',
            trex='tyrannosaurus_call.ogg', splash='craft_splash.ogg', crack='roost_crack.ogg')
CALL = dict(Velociraptor=('raptor', 0.95), Ankylosaurus=('ankylo', 1.0), Dilophosaurus=('dilo', 1.0), Tyrannosaurus=('trex', 1.0))

def schedule(events, hedge_train):
    """-> list of (time_s, clip_key, vol); applies the per-clip minGap throttle like GameController.Sfx."""
    raw = []
    for t, typ, sub in events:
        s = t / 10.0
        if typ == 'TowerShot': raw += [(s, 'peck_shot', 0.09, VOL['peck_shot']), (s + 0.18, 'peck_hit', 0.09, VOL['peck_hit'])]
        elif typ == 'FanSpit': raw.append((s, 'fan', 0.12, VOL['fan']))
        elif typ == 'BoulderLaunch': raw.append((s, 'boulder_shot', 0.15, VOL['boulder_shot']))
        elif typ == 'BoulderImpact': raw.append((s, 'boulder_hit', 0.12, VOL['boulder_hit']))
        elif typ == 'DinoSpit': raw.append((s, 'dilo', 1.6, 0.45))
        elif typ == 'HedgePrick': raw.append((s, 'hedge', 0.25, VOL['hedge']))
        elif typ == 'DinoStrike': k, m = CALL[sub]; raw.append((s, k, 1.4, 0.45 * m))
        elif typ == 'DinoLanded':
            kind, spawn = sub.split(':'); k, m = CALL[kind]
            if int(spawn) == 8: raw.append((s, 'splash', 0.12, 1.0))
            raw.append((s, k, 0.3, 0.75 * m, 'landcall'))
        elif typ == 'StructureDown':
            if sub == 'RoostHeart': raw.append((s, 'crack', 0.1, 0.9))
            elif sub != 'SpikeHedge': raw.append((s, 'boulder_hit', 0.1, 0.8))
    if hedge_train is not None:  # synthetic: three raptors ploughing a hedge (6-tick cooldown each, staggered)
        for k in range(8):
            for j in range(3): raw.append((hedge_train + k * 0.6 + j * 0.2, 'hedge', 0.25, VOL['hedge']))
    raw.sort(key=lambda r: r[0]); last = {}; out = []; land = -1.0
    for r in raw:
        s, key, gap, vol = r[:4]; f = CLIP[key]
        if f in last and s - last[f] < gap: continue
        if len(r) > 4:  # GameController.LandingCallGap: one landing call per 0.15 s across species
            if s - land < 0.15: continue
            land = s
        last[f] = s; out.append((s, key, vol))
    return out

def main():
    ap = argparse.ArgumentParser(); ap.add_argument('events'); ap.add_argument('out')
    ap.add_argument('--audio', default=os.path.join(HERE, '..', '..', 'Assets', 'DinoWorlds', 'Audio'))
    ap.add_argument('--bed-vol', type=float, default=0.25); ap.add_argument('--seconds', type=float, default=20.0)
    ap.add_argument('--hedge-train', type=float, default=None, help='segment-relative start of a synthetic hedge train')
    ap.add_argument('--m3-volumes', action='store_true', help='render with the pre-M4 one-shot volumes')
    a = ap.parse_args()
    if a.m3_volumes: VOL.update(M3_VOL)
    ev = []
    for line in open(a.events):
        p = line.split()
        if len(p) >= 2: ev.append((int(p[0]), p[1], p[2] if len(p) > 2 else '-'))
    # busiest window for peck fire
    shots = np.array([t / 10.0 for t, ty, _ in ev if ty == 'TowerShot'])
    t0 = max(range(int(max(shots.max() - a.seconds, 1))), key=lambda s: np.sum((shots >= s) & (shots < s + a.seconds)))
    sched = [(s - t0, k, v) for s, k, v in schedule(ev, None if a.hedge_train is None else t0 + a.hedge_train) if t0 <= s < t0 + a.seconds]
    n = int(a.seconds * SR); clips = {k: load(os.path.join(a.audio, f)) for k, f in CLIP.items()}
    stems = {k: np.zeros(n + SR) for k in ('peck_hit', 'hedge', 'other')}
    for s, k, v in sched:
        i = int(s * SR); c = clips[k] * v * MASTER; st = stems[k if k in ('peck_hit', 'hedge') else 'other']
        st[i:i + len(c)] += c[:len(st) - i]
    bed2 = load(os.path.join(a.audio, 'battle_loop.ogg'), 2); bedL = bed2[0::2]; bedR = bed2[1::2]
    off = int(5.0 * SR); bedL = np.resize(bedL[off:], n + SR) * a.bed_vol * MASTER; bedR = np.resize(bedR[off:], n + SR) * a.bed_vol * MASTER
    sfx = stems['peck_hit'] + stems['hedge'] + stems['other']
    mixL, mixR = (bedL + sfx)[:n], (bedR + sfx)[:n]
    import wave
    def write(path, l, r):
        pcm = (np.clip(np.stack([l, r], 1), -1, 1) * 32767).astype('<i2')
        with wave.open(path, 'wb') as w: w.setnchannels(2); w.setsampwidth(2); w.setframerate(SR); w.writeframes(pcm.tobytes())
    write(a.out + '_mix.wav', mixL, mixR)
    for k in ('peck_hit', 'hedge'): write(a.out + '_' + k + '_solo.wav', stems[k][:n] + 0, stems[k][:n] + 0)
    bed_m = (bedL + bedR)[:n] / 2
    res = dict(window_start_s=t0, events={k: sum(1 for _, kk, _ in sched if kk == k) for k in ('peck_shot', 'peck_hit', 'hedge')})
    for name, filt in (('rms', lambda x: x), ('lufs', kweight)):
        bed_f = filt(bedL[:n]), filt(bedR[:n])
        bed_st = [db((np.mean(bed_f[0][i:i + int(.4 * SR)] ** 2) + np.mean(bed_f[1][i:i + int(.4 * SR)] ** 2)) / 2) for i in range(0, n - int(.4 * SR), int(.1 * SR))]
        off_db = -0.691 if name == 'lufs' else 0.0  # BS.1770 offset for LUFS (stereo sum of mean squares)
        r = dict(bed_median=np.median(bed_st) + (off_db + 3.01 if name == 'lufs' else 0))
        for k in ('peck_hit', 'hedge'):
            st = filt(stems[k][:n]); hits = [int(s * SR) for s, kk, _ in sched if kk == k]
            if not hits: continue
            lv = [short_term(st, i) for i in hits]; bl = [short_term(bed_m if name == 'rms' else filt(bed_m), i) for i in hits]
            r[k] = dict(median=float(np.median(lv)) + (off_db + 3.01 if name == 'lufs' else 0), vs_bed_db=float(np.median(np.array(lv) - np.array(bl))))
        res[name] = r
    res['true_peak_mix_dbtp'] = max(true_peak(mixL), true_peak(mixR))
    res['true_peak_solo_dbtp'] = {k: true_peak(stems[k][:n]) for k in ('peck_hit', 'hedge')}
    res['clip_true_peak_dbtp'] = {k: true_peak(clips[k]) for k in ('peck_hit', 'hedge')}
    print(json.dumps(res, indent=1, default=float))
    json.dump(res, open(a.out + '_levels.json', 'w'), indent=1, default=float)

if __name__ == '__main__': main()
