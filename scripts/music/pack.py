"""Build the local adaptive listening pack from the original 48 kHz sessions.
Usage: python3 scripts/music/pack.py PATH_TO_CROWN_FIRE OUTPUT_MUSIC_DIRECTORY
"""
from pathlib import Path
import json
import sys
import wave
import numpy as np

root, target = map(Path, sys.argv[1:])
target.mkdir(exist_ok=True, parents=True)
rate = 48000

def read(path):
    with wave.open(str(root / path)) as f:
        assert f.getparams()[:3] == (2, 2, rate)
        return np.frombuffer(f.readframes(f.getnframes()), '<i2').reshape(-1, 2).astype('f') / 32768

def write(name, samples, fade=0):
    if fade:
        n = round(rate * fade)
        ramp = np.sin(np.linspace(0, np.pi / 2, n))[:, None] ** 2
        samples[:n] *= ramp
        samples[-n:] *= ramp[::-1]
    assert np.isfinite(samples).all() and abs(samples).max() < 1, name
    with wave.open(str(target / (name + '.wav')), 'wb') as f:
        f.setparams((2, 2, rate, 0, 'NONE', ''))
        f.writeframes(np.rint(samples * 32767).astype('<i2').tobytes())

def bed(duration):
    return np.zeros((round(duration * rate), 2), 'f')

def place(dst, key, t, offset, duration, level, fade=.05):
    at, start, n, edge = (round(s * rate) for s in (t, offset, duration, fade))
    x = read(key + '.wav')[start:start+n] * level
    x[:edge] *= np.linspace(0, 1, edge)[:, None]
    x[-edge:] *= np.linspace(1, 0, edge)[:, None]
    dst[at:at+n] += x

for src, name in [('Embers','spark'), ('Spread','spread'), ('Canopy','crisis')]:
    write(name, read('Second-Wind/Loops/' + src + '.wav') * .81)

# The building cue sits between spread and crown fire on the same clock.
write('building', .44 * read('Second-Wind/Loops/Spread.wav') +
                  .37 * read('Second-Wind/Loops/Canopy.wav'))
crew = read('Second-Wind/Loops/Wardens.wav') * .65
for name, t, start, span, level in [('Pass',0,0,11,.72), ('Village',8.75,0,12,.76),
                                     ('Hands',20,0,19,.81), ('Together',20,0,28,.78),
                                     ('Pass',50,1.25,9.8,.67)]:
    place(crew, 'Roll-Call/Media/' + name, t, start, span, level)
write('wardens', crew)
water = bed(40)
for key, offset, gain in [('Glass',10,1.15), ('BassClarinet',10,.74), ('Cello',15,.85),
                          ('Undertow',15,.8), ('BowedMetal',20,.76), ('Harmonics',20,.58)]:
    place(water, 'Undertow/Media/' + key, 0, offset, 40, gain, .3)
write('taint', water)
dry = bed(20)
place(dry,'Undertow/Media/Cello',0,1,20,.66,.7)
place(dry,'Undertow/Media/Mandolin',0,0,20,.78,.3)
write('dry',dry)
bank = read('Crossing/Work/Bank.wav') * 9
write('bank', bank, .25)

arrival = bed(3.75)
place(arrival,'Homeward/Media/05-slow',0,.24,3.75,.53,.009)
write('entry',arrival)
tail = bed(7.5)
for key, gain in [('01-light',.8),('02-settle',.5),('03-drift',.6),('18-coal',.85)]:
    place(tail,'Homeward/Media/'+key,0,.25,5,gain,.15)
for i in (9,12,13):
    place(tail,f'Homeward/Media/{i:02}-afterglow',0,.25,2.5,.53,.025)
place(tail,'Homeward/Media/03-wisp',2.5,.25,5,.6,.3)
write('relief',tail)
exhale=bed(7.5)
place(exhale,'Roll-Call/Media/Release',0,21.25,5,2.4,.2)
place(exhale,'Homeward/Media/16-returning',0,.25,5,.72,.17)
place(exhale,'Homeward/Media/15-home',2.5,.25,5,.65,.1)
write('exhale',exhale)

# Only timing metadata for native clips. No game recordings or weather announcements.
library=json.loads((root / 'River-Cues/Timberborn-Cues.json').read_text())
assert library['sampleRate']==rate and len(library['clips'])==14
with (target/'cues.tsv').open('w') as f:
    for clip in library['clips'].values():
        for cue in clip['cues']:
            print(clip['name'],clip['samples'],cue['frame'],cue['use'],sep='\t',file=f)
