import subprocess, numpy as np, sys, json
A='/workspace/dino-worlds-reboot/Assets/DinoWorlds/Audio/'
def load(f):
    raw=subprocess.run(['ffmpeg','-v','quiet','-i',A+f,'-f','f32le','-ac','1','-ar','44100','-'],capture_output=True).stdout
    return np.frombuffer(raw,dtype=np.float32)
def db(x): return 20*np.log10(max(x,1e-9))
def stats(f):
    x=load(f); w=4410
    rms=[np.sqrt(np.mean(x[i:i+w]**2)) for i in range(0,max(1,len(x)-w),w//2)]
    return dict(peak=db(np.max(np.abs(x))), rms=db(np.sqrt(np.mean(x**2))), loud100=db(max(rms)))
vols=json.loads(sys.argv[1])  # name -> in-game volume (before master)
master=0.9
out={}
for f,v in vols.items():
    s=stats(f); g=db(v*master)
    out[f]=(s['peak']+g, s['rms']+g, s['loud100']+g)
bed=out['battle_loop.ogg'][1]
for f,(p,r,l) in out.items():
    print(f"{f:28s} peak {p:6.1f}  rms {r:6.1f}  loudest100ms {l:6.1f} dBFS   vs bed {l-bed:+5.1f} dB")
