# Casco roto de HAMMER (spec docs/naves-13-destruccion.md, 4): la chatarra que queda al destruirse la nave. Parte del .glb del
# casco sano, que no se toca, y todo lo común está en lib/wreck.py. Aquí solo va lo propio de HAMMER.
#
# Uso: blender -b --factory-startup --python-exit-code 1 --python art/blender/hull_hammer_wreck.py -- --out art/blender/out
# Con --no-previews no hace las capturas.
import os
import sys

sys.dont_write_bytecode = True
HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)

import hull_hammer as hull  # noqa: E402
from lib import wreck  # noqa: E402

# Tablas de la spec, 4.2 y 4.3
TABLE = wreck.Table(
    nose=(-2.2, 1.6, 0.46, 0.5, 0.12),
    right_wing=(1.05, 50, 0.8, -52, 0.75, -9, -0.6),
    left_wing=(1.25, -17, 0.7, 22, 0.35, -9, -0.6),
    spine=(0.3, 9, 12),
    roof=(0.62, 0.50),
    wrinkle=1.0,
    tears=[(1.2, 0.1, -2.1, 1.0), (0.2, 0.35, -2.7, 0.9), (0.75, 0.5, 1.4, 0.9), (-1.4, 0.1, -2.1, 0.7),
           (-0.4, 0.9, 0.7, 0.6)],
    fire=[(0.85, 0.45, 2.1), (0.1, 0.95, 0.9), (-0.8, 0.45, 2.3), (0.3, 0.4, -1.9)],
    guts=(155, 0.8, 0.34),
    smallest=0.0001,
    tuck=True,
    partly={"Fin_L_Hazard": 0.8, "Fin_R_Hazard": 0.8})   # su canto asoma por encima de la aleta

# Las dos calcas de cada pareja llevan el mismo dibujo: van en una malla. Las franjas de peligro de las aletas y del
# motor solo se ven con marcas
OVERLAYS = {**{n: ("Livery_Hazard", "livery") for n in hull.LIVERY_HAZARDS},
            **{n: (n[:-2], "decal") for n in hull.DECALS}}
# Los bordes de ataque cambian de material según la pintura (peligro o chapa oscura)
APART = {n: "Canard_LeadingEdge" for n in hull.LEADING_EDGES}
# Interiores negros y reflectores de faro apagado: piezas mínimas que no necesitan material propio
MERGE = {"M_RetroInner": "M_Dark", "M_LiftInner": "M_Dark", "M_Intake": "M_Dark", "M_CabInterior": "M_Dark",
         "M_Reflector_Headlight_L_Reflector": "M_Chrome", "M_Reflector_Headlight_R_Reflector": "M_Chrome"}
GROUPS = {"hazards": ["Livery_Hazard"], "leadingEdges": ["Canard_LeadingEdge"],
          "decals": sorted({n[:-2] for n in hull.DECALS})}
# Con todo el detalle son 160 000 triángulos. Se aligeran las bocas, los tubos, los tornillos, las gomas y las lamas:
# barras redondas y cantos redondeados. Ni el casco, ni la cabina, ni las aletas, ni las tripas
LIGHTER = {"Lift_Bell": 0.35, "Lift_Housing": 0.35, "Extras_M_BlackPaint": 0.45, "Extras_M_Steel": 0.5,
           "EngineBay_M_Steel": 0.4, "EngineBay_M_PlateDark_Bay": 0.4, "Cab_M_Rubber": 0.4, "Cab_M_Steel": 0.4,
           "Fuselage_M_Steel": 0.5, "Engine_L_M_Steel": 0.5, "Engine_R_M_Steel": 0.5, "Canard_L_M_Steel": 0.5,
           "Canard_R_M_Steel": 0.5, "Beacon_Boost_M_BeaconCage_NoShadow": 0.5, "Beacon_Damage_M_BeaconCage_NoShadow": 0.5}
DECAL_SIZES = {"Decal_Unit": (512, 384), "Decal_Logo": (512, 512), "Decal_NoStep": (512, 160), "Decal_Hot": (512, 160),
               "Decal_Cab": (512, 128)}

if __name__ == "__main__":
    wreck.run(hull, "hull_hammer", "HullHammerWreck", TABLE, OVERLAYS, GROUPS, LIGHTER, DECAL_SIZES, APART, MERGE,
              hull.preview_paint_materials)
