// Fetches the inputs of the video compositions into public/<composition>/ (not in Git) from where the registry says they are:
//   assets-branch       a binary on the orphan branch media-assets (voice, footage, prepared stills): git show media-assets:<path>
//   screenshots-branch  a published documentation screenshot (git show docs-screenshots:img/docs/...), once per language ({lang})
//   repository          a file of the repository (fonts, brand marks), copied
//   generated           built from the repository (clip.json: the UI strings and image sizes of every language)
// and checks every checksum the registry records (a mismatch is reported; `media video inputs <id> --write` records new ones).
//
//   node scripts/fetch-inputs.mjs [<composition id> ...]
import {execFileSync} from 'node:child_process';
import {createHash} from 'node:crypto';
import {copyFileSync, mkdirSync, readFileSync, writeFileSync} from 'node:fs';
import {dirname, join, resolve} from 'node:path';
import {fileURLToPath} from 'node:url';

const project = resolve(dirname(fileURLToPath(import.meta.url)), '..');
const repo = resolve(project, '..', '..', '..');

/** The values of a .resx file (key -> value). */
export function parseResx(xml) {
  const values = {};
  for (const m of xml.matchAll(/<data name="([^"]+)"[^>]*>\s*<value>([\s\S]*?)<\/value>/g))
    values[m[1]] = m[2].replace(/&lt;/g, '<').replace(/&gt;/g, '>').replace(/&quot;/g, '"').replace(/&apos;/g, "'").replace(/&amp;/g, '&');
  return values;
}

/** The UI languages of the application (code and direction), in the order of UiLanguages.cs. */
export function uiLanguages(source) {
  return [...source.matchAll(/new\("([a-z]{2,3})",\s*"[^"]*",\s*"[^"]*",\s*(true|false)\)/g)].map((m) => ({code: m[1], dir: m[2] === 'true' ? 'rtl' : 'ltr'}));
}

/** A generated clip.json: `strings:TitleKey,SubtitleKey;page:<shot>;detail:<shot>` for every language of the composition. */
export function buildClip(spec, languages, resx, metadata) {
  const parts = Object.fromEntries(spec.split(';').map((p) => p.split(':')));
  const [titleKey, subtitleKey] = parts.strings.split(',');
  const clip = {};
  for (const {code, dir} of languages) {
    const strings = resx[code] ?? {};
    const neutral = resx.en ?? {};
    const size = (shot) => {
      const entry = metadata[shot]?.[code]?.dark;
      if (!entry) throw new Error(`no published ${shot} ${code}.dark`);
      return {file: `${code}/${shot.replace('/', '-')}.webp`, width: entry.width, height: entry.height};
    };
    clip[code] = {title: strings[titleKey] ?? neutral[titleKey], subtitle: strings[subtitleKey] ?? neutral[subtitleKey], dir, page: size(parts.page), detail: size(parts.detail)};
  }
  return clip;
}

const sha256 = (bytes) => createHash('sha256').update(bytes).digest('hex');
const git = (...args) => execFileSync('git', ['-C', repo, ...args], {maxBuffer: 1 << 30});

function main() {
  const registry = JSON.parse(readFileSync(join(repo, 'tools/media/videos/videos.registry.json'), 'utf8'));
  const wanted = process.argv.slice(2);
  const languagesSource = readFileSync(join(repo, 'src/ContextIndex.Web/UiLanguages.cs'), 'utf8');
  const allLanguages = uiLanguages(languagesSource);
  let problems = 0;
  for (const composition of registry.compositions) {
    if (wanted.length && !wanted.includes(composition.id)) continue;
    const out = join(project, composition.publicDir);
    const languages = allLanguages.filter((l) => composition.languages.includes(l.code));
    for (const input of composition.inputs) {
      const targets = input.path.includes('{lang}') ? languages.map((l) => l.code) : [null];
      for (const lang of targets) {
        const path = lang ? input.path.replaceAll('{lang}', lang) : input.path;
        const target = join(out, path);
        mkdirSync(dirname(target), {recursive: true});
        let bytes;
        if (input.source === 'assets-branch') bytes = git('show', `media-assets:${input.from ?? `${composition.id}/${input.path}`}`);
        else if (input.source === 'screenshots-branch') bytes = git('show', `docs-screenshots:${input.from.replaceAll('{lang}', lang)}`);
        else if (input.source === 'repository') bytes = readFileSync(join(repo, input.from));
        else if (input.source === 'generated') {
          const resx = {};
          for (const {code} of allLanguages)
            resx[code] = parseResx(readFileSync(join(repo, `src/ContextIndex.Web/Resources/SharedResource${code === 'en' ? '' : '.' + code}.resx`), 'utf8'));
          const metadata = JSON.parse(readFileSync(join(repo, 'docs-site/src/data/screenshots.json'), 'utf8'));
          bytes = Buffer.from(JSON.stringify(buildClip(input.from, languages, resx, metadata), null, 2) + '\n');
        } else throw new Error(`${composition.id}: unknown input source ${input.source}`);
        writeFileSync(target, bytes);
        const expected = lang ? input.sha256ByLanguage?.[lang] : input.sha256;
        const actual = sha256(bytes);
        if (expected && expected !== actual) {
          problems++;
          console.warn(`  ${composition.id}: ${path} differs from the registry (${actual.slice(0, 12)} instead of ${expected.slice(0, 12)})`);
        }
      }
    }
    console.log(`${composition.id}: ${composition.inputs.length} input(s) in ${composition.publicDir}`);
  }
  if (problems) {
    console.warn(`${problems} input(s) differ from the registry: check them, then record them with media video inputs <id> --write`);
    process.exitCode = 1;
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
