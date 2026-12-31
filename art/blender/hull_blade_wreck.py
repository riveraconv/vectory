# Casco roto de BLADE (spec docs/naves-13-destruccion.md, 4): la chatarra que queda al destruirse la nave. Parte del .glb del
# casco sano, que no se toca, y todo lo común está en lib/wreck.py. Aquí solo va lo propio de BLADE.
#
# Uso: blender -b --factory-startup --python-exit-code 1 --python art/blender/hull_blade_wreck.py -- --out art/blender/out
# Con --no-previews no hace las capturas.
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import hull_blade as hull  # noqa: E402
from lib import wreck  # noqa: E402

# Tablas de la spec, 4.2 y 4.3
TABLE = wreck.Table(
    nose=(-2.0, 3.2, 0.36, 1.15, 0.35),
    right_wing=(0.62, 68, 0.55, -50, 0.4, -1.6, 9),
    left_wing=(0.75, -24, 0.5, 20, 0.3, -1.6, 9),
    spine=(0.3, -11, 14),
    roof=(0.42, 0.45),
    wrinkle=0.85,
    tears=[(0.62, 0.05, 0.7, 0.95), (0.1, 0.1, -2.9, 1.0), (0.35, 0.25, 1.5, 0.7), (-0.75, 0.1, 1.5, 0.6),
           (-0.2, 0.2, -1.3, 0.5)],
    fire=[(0.6, 0.2, 2.3), (0.1, 0.3, 0.5), (-0.55, 0.2, 2.7), (0.15, 0.1, -2.3)],
    guts=(142, 0.5, 0.06),
    smallest=0.0001,
    tuck=True,
    directions=260)   # en 110 direcciones, su casco afilado solo da 26 puntos

# El antideslizante es una chapa pegada a la piel: se dobla con ella. Las calcas, sueltas y con su nombre
OVERLAYS = {"Fuselage_M_AntiSlip": ("Wreck_AntiSlip", "overlay"), **{n: (n, "decal") for n in hull.DECALS}}
# Las puntas cambian de material según la pintura (peligro o camuflaje)
APART = {n: "Prong_Tips" for n in hull.TIPS}
GROUPS = {"tips": ["Prong_Tips"], "decals": hull.DECALS}
LIGHTER = {"Lift_Bell": 0.35, "Lift_Housing": 0.35}
DECAL_SIZES = {"Decal_Number": (1024, 320), "Decal_Insignia": (512, 512)}

if __name__ == "__main__":
    wreck.run(hull, "hull_blade", "HullBladeWreck", TABLE, OVERLAYS, GROUPS, LIGHTER, DECAL_SIZES, APART,
              paint=hull.preview_paint_materials)
