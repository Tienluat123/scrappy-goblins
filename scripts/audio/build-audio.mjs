// Renders the AUD-001 audio. See README.md.
import { execFileSync } from 'node:child_process';
import { mkdirSync, writeFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';
import { EFFECTS } from './effects.mjs';
import { tracks } from './music.mjs';
import { finish, wav } from './synth.mjs';

const audio = join(dirname(fileURLToPath(import.meta.url)), '../../ScrappyGoblins/Assets/_Game/Content/Audio');
for (const folder of ['SFX', 'Voice', 'Music']) mkdirSync(join(audio, folder), { recursive: true });

for (const [name, make] of Object.entries(EFFECTS)) {
  const file = join(name.startsWith('VOX_') ? 'Voice' : 'SFX', `${name}.wav`);
  writeFileSync(join(audio, file), wav(finish(make())));
  console.log(file);
}
for (const [name, make] of Object.entries(tracks())) {
  execFileSync('ffmpeg', ['-v', 'error', '-y', '-i', '-', '-c:a', 'libvorbis', '-q:a', '5', '-fflags', '+bitexact', '-flags:a', '+bitexact', join(audio, 'Music', `${name}.ogg`)], { input: wav(...make()), maxBuffer: 1 << 28 });
  console.log(`Music/${name}.ogg`);
}
