# Casco roto de VECTOR (spec docs/naves-13-destruccion.md, 4): la chatarra que queda al destruirse la nave. Parte del .glb del
# casco sano, que no se toca, y todo lo común está en lib/wreck.py. Aquí solo va lo propio de VECTOR.
#
# Uso: blender -b --factory-startup --python-exit-code 1 --python art/blender/hull_vector_wreck.py -- --out art/blender/out
# Con --no-previews no hace las capturas.
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import hull_vector as hull  # noqa: E402
from lib import wreck  # noqa: E402

# Tablas de la spec, 4.2 y 4.3
TABLE = wreck.Table(
    nose=(-1.7, 2.3, 0.40, 0.62, -0.05),
    right_wing=(1.05, 62, 0.95, -58, 0.5, -9, 9),
    left_wing=(1.5, -20, 0.7, 16, 0.25, -9, 9),
    spine=(0.35, 10, 13),
    roof=(0.42, 0.42),
    wrinkle=1.0,
    tears=[(1.05, 0.05, 0.9, 1.1), (0.1, 0.2, -2.5, 1.1), (0.55, 0.3, 1.5, 0.75), (-1.3, 0.1, 1.7, 0.7),
           (-0.25, 0.25, -0.9, 0.45)],
    fire=[(0.95, 0.2, 2.2), (0.25, 0.35, 0.3), (-0.8, 0.2, 2.6), (0.2, 0.15, -2.1)],
    guts=(155, 0.62, 0.1))

# La librea se junta por color. Las calcas siguen sueltas y con su nombre: el juego pinta cada una con su dibujo
OVERLAYS = {**{n: ("Livery_Stripes", "livery") for n in hull.STRIPES}, **{n: ("Livery_Pins", "livery") for n in hull.PINS},
            **{n: (n, "decal") for n in hull.DECALS}}
GROUPS = {"stripes": ["Livery_Stripes"], "pins": ["Livery_Pins"], "decals": hull.DECALS}
# Las bocas de sustentación llevan 18 000 triángulos: dos quintos de los del casco
LIGHTER = {"Lift_Bell": 0.35, "Lift_Housing": 0.35}

DECAL_SIZES = {"Decal_Number_Nose": (512, 512), "Decal_Number_Pod": (640, 384), "Decal_Sponsor": (1024, 256),
               "Decal_Checker": (512, 128)}

if __name__ == "__main__":
    wreck.run(hull, "hull_vector", "HullVectorWreck", TABLE, OVERLAYS, GROUPS, LIGHTER, DECAL_SIZES)
