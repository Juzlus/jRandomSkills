# usage: python compile_hud.py [--loose] [--name skills_dev1] [--only panorama|effects] <addon name>...
# copies Content into every given workshop addon and compiles it there, so all addons ship the same files
import argparse
import os
import re
import shutil
import subprocess
import sys

import build_hud as hud

DEFAULT = r'C:\Program Files (x86)\Steam\steamapps\common\Counter-Strike Global Offensive'
KINDS = {'layout': '.xml', 'styles': '.css', 'images': '.svg'}
PACK = os.path.join('custom_game', 'jrandomskills')
POST = os.path.join('lighting', 'postprocessing', 'effects', 'jrandomskills')
SKILLS = os.path.join(hud.HERE, '..', '..', 'jRandomSkills - SRC Files', 'src', 'player', 'ISkill.cs')
EFFECTS = {'materials': ('.vtex', '.vmat'), 'models': ('.vmdl',), 'particles': ('.vpcf',), 'sounds': ('.wav',), 'soundevents': ('.vsndevts',), POST: ('.vpost',)}


def panorama(content, name, images):
    files = []
    for kind, ext in KINDS.items():
        if kind == 'images' and not images:
            continue
        source = os.path.join(hud.CONTENT, kind, 'custom_game', hud.PACK)
        target = os.path.join(content, 'panorama', kind, 'custom_game', 'jrandomskills')
        os.makedirs(target, exist_ok=True)
        for f in sorted(os.listdir(source)):
            if not f.endswith(ext) or (name != hud.NAME and kind != 'images' and f != hud.NAME + ext):
                continue
            with open(os.path.join(source, f), encoding='utf-8') as r:
                data = r.read()
            if kind == 'layout' and name != hud.NAME:
                data = data.replace(f'/{hud.NAME}.vcss_c', f'/{name}.vcss_c')
            path = os.path.join(target, f if name == hud.NAME or kind == 'images' else name + ext)
            with open(path, 'w', encoding='utf-8', newline='\n') as w:
                w.write(data)
            files.append(path)
    return files + (kill_icons(content) if images else [])


def kill_icons(content):
    # the game shows the weapon name of a kill as text and loads icons/equipment/<weapon name>.svg, so the file is named like the skill
    with open(SKILLS, encoding='utf-8-sig') as r:
        names = re.findall(r'^\s+(\w+)', re.search(r'enum Skills\s*\{(.*?)\}', r.read(), re.S)[1], re.M)
    target = os.path.join(content, 'panorama', 'images', 'icons', 'equipment')
    os.makedirs(target, exist_ok=True)
    files = []
    for name in names:
        source = os.path.join(hud.CONTENT, 'images', 'custom_game', hud.PACK, f'sk_{name.lower()}.svg')
        if os.path.isfile(source):
            files.append(os.path.join(target, re.sub('(?<=[a-z0-9])(?=[A-Z])', ' ', name).lower() + '.svg'))
            shutil.copyfile(source, files[-1])
    return files


def effects(content, game):
    files = []
    for kind, extensions in EFFECTS.items():
        folder = kind if kind in ('soundevents', POST) else os.path.join(kind, PACK)
        source = os.path.join(os.path.dirname(hud.CONTENT), folder)
        target = os.path.join(content, folder)
        if not os.path.isdir(source):
            continue
        os.makedirs(target, exist_ok=True)
        for f in sorted(os.listdir(source)):
            if f.endswith('_c'):
                os.makedirs(os.path.join(game, folder), exist_ok=True)
                shutil.copyfile(os.path.join(source, f), os.path.join(game, folder, f))
                continue
            shutil.copyfile(os.path.join(source, f), os.path.join(target, f))
            if f.endswith(extensions):
                files.append(os.path.join(target, f))
    return files


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('addons', nargs='+')
    ap.add_argument('--game', default=os.environ.get('CS2_PATH', DEFAULT))
    ap.add_argument('--name', default=hud.NAME)
    ap.add_argument('--loose', action='store_true')
    ap.add_argument('--no-images', action='store_true')
    ap.add_argument('--only', choices=['panorama', 'effects'])
    a = ap.parse_args()
    compiler = os.path.join(a.game, 'game', 'bin', 'win64', 'resourcecompiler.exe')
    if not os.path.isfile(compiler):
        sys.exit(f'resourcecompiler.exe not found, pass --game <CS2 folder>: {compiler}')

    failed = 0
    for addon in a.addons:
        content = os.path.join(a.game, 'content', 'csgo_addons', addon)
        game = os.path.join(a.game, 'game', 'csgo_addons', addon)
        files = [] if a.only == 'effects' else panorama(content, a.name, not a.no_images)
        files += [] if a.only == 'panorama' else effects(content, game)
        lst = os.path.join(content, 'jrandomskills_files.txt')
        with open(lst, 'w', encoding='utf-8') as w:
            w.write('\n'.join(files))
        r = subprocess.run([compiler, '-nop4', '-f', '-filelist', lst], cwd=os.path.dirname(compiler), capture_output=True, text=True, errors='ignore')
        os.remove(lst)
        lines = [l for l in r.stdout.splitlines() if 'rror' in l or 'compiled,' in l]
        print(addon, *(lines or r.stdout.splitlines()[-4:]), sep='\n  ')
        built = 0
        for f in files:
            rel = os.path.relpath(f, content)
            base, ext = os.path.splitext(rel)
            out = os.path.join(game, base + ('.vsnd' if ext == '.wav' else '.v' + ext[1:].removeprefix('v')) + '_c')
            if not os.path.isfile(out):
                failed += 1
                print('  missing', rel)
                continue
            built += 1
            if a.loose:
                loose = os.path.join(a.game, 'game', 'csgo', os.path.relpath(out, game))
                os.makedirs(os.path.dirname(loose), exist_ok=True)
                shutil.copyfile(out, loose)
        for kind in ('materials', 'models', 'particles', 'sounds') if a.loose and a.only != 'panorama' else ():
            shutil.copytree(os.path.join(game, kind, PACK), os.path.join(a.game, 'game', 'csgo', kind, PACK), dirs_exist_ok=True)
        print(f'  {built}/{len(files)} files')
    sys.exit(1 if failed else 0)


if __name__ == '__main__':
    main()
