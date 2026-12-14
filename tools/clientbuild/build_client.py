import json, os, shutil, struct, subprocess, sys

REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), '..', '..'))

def main(template, out):
    exe = [f for f in os.listdir(template) if f.endswith('.exe') and not f.startswith('UnityCrashHandler')][0]
    name = exe[:-4]
    if os.path.exists(out): shutil.rmtree(out)
    shutil.copytree(template, out)
    os.rename(os.path.join(out, exe), os.path.join(out, 'AnimalFighter.exe'))
    os.rename(os.path.join(out, name + '_Data'), os.path.join(out, 'AnimalFighter_Data'))
    data = os.path.join(out, 'AnimalFighter_Data')

    managed = os.path.join(data, 'Managed')
    proj = os.path.join(REPO, 'tools', 'clientbuild', 'ClientPlayer.csproj')
    subprocess.run(['dotnet', 'build', proj, '-c', 'Release', '-v', 'q', f'-p:UnityManaged={os.path.abspath(os.path.join(template, name + "_Data", "Managed"))}'], check=True)
    shutil.copy(os.path.join(REPO, 'tools', 'clientbuild', 'bin', 'Assembly-CSharp.dll'), os.path.join(managed, 'Assembly-CSharp.dll'))

    with open(os.path.join(data, 'RuntimeInitializeOnLoads.json'), 'w') as f:
        json.dump({"root": [{"assemblyName": "Assembly-CSharp", "nameSpace": "AnimalFighter", "className": "Bootstrap",
                             "methodName": "AutoStart", "loadTypes": 0, "isUnityClass": False}]}, f)

    dst = os.path.join(data, 'StreamingAssets', 'PixelArt')
    os.makedirs(dst, exist_ok=True)
    src = os.path.join(REPO, 'AnimalFighterClient', 'Assets', 'Resources', 'PixelArt')
    for f in os.listdir(src):
        if f.endswith('.png'): shutil.copy(os.path.join(src, f), dst)

    try:
        import UnityPy
        path = os.path.join(data, 'globalgamemanagers')
        env = UnityPy.load(path)
        ser = lambda b: struct.pack('<i', len(b)) + b + b'\0' * ((4 - len(b) % 4) % 4)
        for obj in env.objects:
            if obj.type.name == 'PlayerSettings':
                raw = obj.get_raw_data()
                old = ser(name.encode()); i = raw.find(old)
                if i >= 0:
                    obj.set_raw_data(raw[:i] + ser(b'AnimalFighter') + raw[i + len(old):])
                    saved = [f.save() for f in env.files.values()]
                    with open(path, 'wb') as fp: fp.write(saved[0])
                break
        app = os.path.join(data, 'app.info')
        company = open(app, encoding='utf-8').read().split('\n')[0]
        open(app, 'w', encoding='utf-8', newline='').write(company + '\nAnimalFighter')
    except ImportError:
        print('UnityPy 가 없어 창 제목은 그대로 둡니다 (pip install UnityPy)')

    print('완성 :', os.path.join(out, 'AnimalFighter.exe'))

if __name__ == '__main__':
    if len(sys.argv) != 3:
        print(__doc__); sys.exit(1)
    main(sys.argv[1], sys.argv[2])
