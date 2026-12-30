"""Saca los contornos de choque de un casco 3D (spec docs/naves-9-colision.md, 2.2) y los escribe en C#, listos para
pegarlos en scripts/Ship/HullShapes.cs. Es para las naves nuevas y para cuando cambie un casco (una prueba avisa).

De la silueta en planta del .glb saca la envolvente convexa (contra el muro) y una pieza convexa por cada tramo entre
cortes (entre naves). Los cortes van donde el casco se ensancha o se estrecha de golpe, para que las piezas no tapen huecos.

Uso, desde la raiz del repo:
  python tools/make_hull_shapes.py Nombre assets/ships/hull_x.glb [--cuts 3.13 1.33] [--skip Nose_Pitot]

--cuts: metros hacia el morro (f) de cada corte. --skip: piezas del modelo que no chocan.
"""
import argparse
import json
import math
import struct

from make_hull_extremes import IDENTITY, multiply, node_matrix

TOLERANCE = 0.015   # m que puede perder el contorno al simplificarlo


def triangles(path, skip):
    """Los triangulos del modelo en planta: tres puntos (x, f) cada uno."""
    with open(path, "rb") as f:
        data = f.read()
    length = struct.unpack_from("<I", data, 12)[0]
    gltf = json.loads(data[20:20 + length])
    binary = data[28 + length:]

    def read(index, fmt, count):
        accessor = gltf["accessors"][index]
        view = gltf["bufferViews"][accessor["bufferView"]]
        start = view.get("byteOffset", 0) + accessor.get("byteOffset", 0)
        stride = view.get("byteStride", struct.calcsize("<" + fmt) * count)
        return [struct.unpack_from(f"<{count}{fmt}", binary, start + k * stride) for k in range(accessor["count"])]

    found = []

    def visit(index, parent):
        node = gltf["nodes"][index]
        if node.get("name") in skip:
            return
        m = multiply(parent, node_matrix(node))
        if "mesh" in node:
            for primitive in gltf["meshes"][node["mesh"]]["primitives"]:
                points = [(sum(m[0][c] * p[c] for c in range(3)) + m[0][3], -sum(m[2][c] * p[c] for c in range(3)) - m[2][3])
                          for p in read(primitive["attributes"]["POSITION"], "f", 3)]
                if "indices" in primitive:
                    kind = {5121: "B", 5123: "H", 5125: "I"}[gltf["accessors"][primitive["indices"]]["componentType"]]
                    order = [i[0] for i in read(primitive["indices"], kind, 1)]
                else:
                    order = range(len(points))
                order = list(order)
                found.extend(tuple(points[i] for i in order[k:k + 3]) for k in range(0, len(order), 3))
        for child in node.get("children", []):
            visit(child, m)

    for root in gltf["scenes"][gltf.get("scene", 0)]["nodes"]:
        visit(root, IDENTITY)
    return found


def slice_points(found, low, high):
    """Puntos del lado derecho de la silueta entre f = low y f = high, con los cruces por los dos cortes."""
    points = set()
    for triangle in found:
        for i in range(3):
            a, b = triangle[i], triangle[(i + 1) % 3]
            if low <= a[1] <= high:
                points.add((abs(a[0]), a[1]))
            for cut in (low, high):
                if (a[1] - cut) * (b[1] - cut) < 0:
                    t = (cut - a[1]) / (b[1] - a[1])
                    points.add((abs(a[0] + (b[0] - a[0]) * t), cut))
    return points


def convex(points):
    """Lado derecho de la envolvente convexa del contorno simetrico, del morro a la popa."""
    both = sorted({(round(f, 4), round(x * side, 4)) for x, f in points for side in (1, -1)}, reverse=True)
    chain = []
    for f, x in both:
        while len(chain) > 1:
            (f0, x0), (f1, x1) = chain[-2:]
            if (x1 - x0) * (f0 - f) - (x - x0) * (f0 - f1) > 0:
                break
            chain.pop()
        chain.append((f, x))
    side = [(x, f) for f, x in chain if x >= 0]
    # La popa plana: la cadena acaba en el punto mas a la izquierda; falta su espejo si no estaba
    back = min(f for _, f in points)
    widest = max(x for x, f in points if round(f, 4) == round(back, 4))
    if side[-1] != (round(widest, 4), round(back, 4)):
        side.append((round(widest, 4), round(back, 4)))
    return side


def reach(side, angle):
    return max(abs(x * math.cos(angle)) + f * math.sin(angle) for x, f in side)


def simplify(side):
    """Quita puntos mientras el alcance no pierda mas de TOLERANCE en ningun rumbo."""
    angles = [math.radians(k) for k in range(-90, 91)]
    full = [reach(side, a) for a in angles]
    side = list(side)
    while len(side) > 2:
        losses = []
        for i in range(len(side)):
            rest = side[:i] + side[i + 1:]
            losses.append((max(w - reach(rest, a) for w, a in zip(full, angles)), i))
        loss, i = min(losses)
        if loss > TOLERANCE:
            break
        side.pop(i)
    return side


def text(side):
    return "new Vector2[] { " + ", ".join(f"new({round(x, 2):g}f, {round(f, 2):g}f)" for x, f in side) + " }"


def main():
    parser = argparse.ArgumentParser(description="Contornos de choque de un casco 3D")
    parser.add_argument("name")
    parser.add_argument("glb")
    parser.add_argument("--cuts", type=float, nargs="*", default=[])
    parser.add_argument("--skip", nargs="*", default=[])
    args = parser.parse_args()
    found = triangles(args.glb, args.skip)
    every = [p for t in found for p in t]
    front, back = max(p[1] for p in every), min(p[1] for p in every)
    width = max(abs(p[0]) for p in every)
    limits = [front] + sorted(args.cuts, reverse=True) + [back]
    lists = [slice_points(found, back, front)] + [slice_points(found, low, high) for high, low in zip(limits, limits[1:])]
    if len(limits) == 2:
        lists = lists[:1] * 2
    print(f"\tpublic static readonly HullShape {args.name} = new({width:.2f}f, {front:.2f}f, {-back:.2f}f,")
    print(",\n".join("\t\t" + text(simplify(convex(p))) for p in lists) + ");")


if __name__ == "__main__":
    main()
