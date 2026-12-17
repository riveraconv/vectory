r"""VECTORY · Atmósfera: genera las LUT de etalonaje (una por ambientación).

Misma función que la maqueta designs/circuito-atmosfera.html (gradeFn + lutData),
así lo que se ve en la maqueta es lo que sale en el juego.

Uso (desde la raíz del repo; Python 3.13 con Pillow, fuera del juego). El
python del PATH no vale, y sin -I, porque Pillow está en el site del usuario:
    C:\Users\Endeavour\AppData\Local\Programs\Python\Python313\python.exe tools/make_atmosphere_luts.py docs/circuito-atmosfera-lut/atmosfera-valores.json circuits/ambience/lut --neutral

- Entrada: el JSON que copia la maqueta («Copiar JSON»). Solo lee
  ambientaciones.<id>.etalonaje.
- Salida: lut_<recurso>.png, tira de 1024 × 32 (32 cortes por azul; en cada
  corte, rojo en horizontal y verde en vertical, verde 0 arriba).
- Muestreo centrado: Godot lee la LUT 3D con la coordenada tal cual, sin medio
  texel de margen, así que el texel k guarda la función evaluada en
  (k + 0,5) / 32, no en k / 31. Con eso la neutra es la identidad para Godot
  (spec docs/circuito-atmosfera.md, 5.2, y el historial de la etapa 0). Las
  PNG de docs/circuito-atmosfera-lut/ son las de la spec, con k / 31: no valen
  para el juego.
- En Godot: importar como Texture3D, 32 cortes en horizontal y 1 en vertical,
  sin mipmaps y sin pérdidas (circuits/ambience/lut/*.png.import).
- --neutral escribe además lut_neutral.png (identidad, con el mismo
  muestreo), la que usa el juego con «NO LUT» o ACTUAL en el modo de comparar.
"""
import json
import sys
from pathlib import Path

from PIL import Image

N = 32
PIVOT = 0.45


def lum(r, g, b):
    return 0.2126 * r + 0.7152 * g + 0.0722 * b


def hex3(h):
    h = h.lstrip('#')
    return [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]


def clamp01(x):
    return min(1.0, max(0.0, x))


def grade_fn(g):
    temp, tint = g['temperatura'], g['tinte']
    wr, wg, wb = 1 + 0.1 * temp + 0.02 * tint, 1 - 0.06 * tint, 1 - 0.1 * temp + 0.02 * tint
    wl = lum(wr, wg, wb)
    wr, wg, wb = wr / wl, wg / wl, wb / wl
    sh, hi = hex3(g['sombras']['color']), hex3(g['luces']['color'])
    sl, hl = max(0.02, lum(*sh)), max(0.02, lum(*hi))
    shn, hin = [v / sl for v in sh], [v / hl for v in hi]
    sha, hia = g['sombras']['fuerza'], g['luces']['fuerza']
    black, con, sat = g['negros'], g['contraste'], g['saturacion']

    def s_curve(x):
        x = clamp01(x)
        if x < PIVOT:
            return PIVOT * (x / PIVOT) ** con
        return 1 - (1 - PIVOT) * ((1 - x) / (1 - PIVOT)) ** con

    def f(r, gg, b):
        r, gg, b = r * wr, gg * wg, b * wb
        k = 1 - black
        r, gg, b = max(0.0, r - black) / k, max(0.0, gg - black) / k, max(0.0, b - black) / k
        r, gg, b = s_curve(r), s_curve(gg), s_curve(b)
        l = lum(r, gg, b)
        r, gg, b = l + (r - l) * sat, l + (gg - l) * sat, l + (b - l) * sat
        l = clamp01(lum(r, gg, b))
        ws, wh = (1 - l) ** 2 * sha, l * l * hia
        r *= (1 + (shn[0] - 1) * ws) * (1 + (hin[0] - 1) * wh)
        gg *= (1 + (shn[1] - 1) * ws) * (1 + (hin[1] - 1) * wh)
        b *= (1 + (shn[2] - 1) * ws) * (1 + (hin[2] - 1) * wh)
        return clamp01(r), clamp01(gg), clamp01(b)

    return f


def strip(f):
    img = Image.new('RGB', (N * N, N))
    px = img.load()
    for b in range(N):
        for g in range(N):
            for r in range(N):
                # Centro del texel: Godot no deja medio texel de margen
                o = f((r + 0.5) / N, (g + 0.5) / N, (b + 0.5) / N)
                px[b * N + r, g] = tuple(round(v * 255) for v in o)
    return img


def main():
    if len(sys.argv) < 3:
        print(__doc__)
        sys.exit(1)
    data = json.loads(Path(sys.argv[1]).read_text(encoding='utf-8'))
    out = Path(sys.argv[2])
    out.mkdir(parents=True, exist_ok=True)
    for key, amb in data['ambientaciones'].items():
        name = Path(amb['etalonaje']['lut']).name
        strip(grade_fn(amb['etalonaje'])).save(out / name)
        print('ok', key, name)
    if '--neutral' in sys.argv:
        strip(lambda r, g, b: (r, g, b)).save(out / 'lut_neutral.png')
        print('ok neutral lut_neutral.png')


if __name__ == '__main__':
    main()
