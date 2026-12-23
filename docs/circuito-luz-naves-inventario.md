# VECTORY — Inventario para `circuito-luz-naves`

2026-12-23 · sobre 0.46.3 (`f28cf13`) · Para escribir la spec. No cambia código.

**Ya elegido en la maqueta 7** (`designs/circuito-luz-naves.html`): casco y cabina con la luz del circuito y sus reflejos, y sombra de contacto «marcada».

## 1. Qué recibe hoy cada cosa

| Luz | Casco (tuyo y rivales) | Cabina y copia del morro |
|---|---|---|
| Luces propias (`HullLightRig`: principal con sombra, contraluz naranja, relleno azul) | Sí, × `HullLights` (2 de noche, 1 de día) | Copia del morro: otro juego igual, **sin** `HullLights`. Cabina: su principal y su lámpara |
| Ambiente y reflejo del cielo de la ambientación | Sí | **No**: panorama y ambiente fijos de cada nave |
| Etalonaje (LUT) | Sí | Solo la cabina |
| Sol o luna | No (excluido a propósito) | No |
| Postes (6 focos) | No, pero la nave **sí da sombra** con los 2 que la llevan | No |
| Luces del túnel (8) y sus sondas de reflejo | **Sí** | No |
| Sondas de la pista (reflejos de barrera y piezas) | No, solo las piezas | No |
| Labio de la barrera | No: está pintado en los shaders del kit | No |
| Destello de choque en la barrera (2 luces) | No | No (la cabina tiene sus luces de chispas) |
| Meta, checkpoints y semáforo | No: traen puntos `L_*`, pero **no hay luz real** en el juego, solo emisión | No |

La maqueta y el catálogo son anteriores a dos cambios: la barrera **ya no tiene luces reales** (0.46.3) y el túnel **ya alumbra los cascos**.

## 2. Probado en el juego (sonda, `circuit_01`, VECTOR, persecución)

- **Los postes en el casco se hacen con la máscara de luz** (`LightPostPool`), sin tocar materiales. Sin errores.
- **Las luces propias tapan las del circuito.** Con ellas como hoy (n1), entre postes el casco apenas cambia. Bajo la luminaria, brillo medio del casco (0–255) y parte quemada:

| Luces propias (n1) | Sin poste | Con poste | Quemado con poste |
|---|---|---|---|
| × 1 (hoy) | 120 | 150 | 8 % |
| × 0,5 | 100 | 140 | 0,6 % |
| × 0,25 | 83 | 136 | 0,5 % |

- A cero, el casco queda casi negro de noche: hacen falta como relleno. **Punto de partida: × 0,5 de noche** (`HullLights` 1 en n1 y n2). × 0,25 marca más el paso bajo cada poste, pero oscurece la nave entre ellos.
- **De día** (d2) los postes no se notan en el casco. Ahí contaría el sol, que no se ha probado.
- **Imitar el labio con dos luces suaves** a los lados de la nave funciona: deja un filo azul en los costados.
- **Coste de los postes en los cascos** (n2, 4 carreras de 45 s alternando por tramos, con rivales): −0,03 ms (IC 95 %: de −0,44 a +0,40). No se ve coste, aunque el ruido no descarta unas décimas. Sin medir: cabina, luces del labio y sombra de contacto.

## 3. Opciones

### 3.1 Barrera en el casco
- **A · Dos luces sin sombra para tu casco (elegida; los rivales, en la sección 4).** Una por lado, a la altura del labio, con la intensidad según la distancia a cada barrera y el color de `CurveOrangeSpans` (azul, o naranja en curvas y crestas). Barata y sin tocar materiales.
- **B · Pintarla en el shader del casco.** Vale para todas las naves, pero los cascos usan `StandardMaterial3D` y pide otra pasada sobre 25.000–67.000 triángulos por nave.
- **C · Teñir el relleno y el contraluz propios.** Sin luces nuevas, pero los rivales comparten un solo juego y saldrían todos iguales.

### 3.2 Cabina
Se dibuja en un **mundo 3D aparte**: ninguna luz de la pista puede llegarle. Hay que imitarla.
- **A · Luces espejo (recomendada).** Dos o tres luces fijas en el mundo de la cabina que copian posición, color y energía de las más cercanas (postes o túnel), en los ejes de la nave, más las dos del labio. Sin sombra: el mundo de la cabina no tiene atlas de sombras para ellas. La copia del morro comparte ese mundo y también las recibiría.
- **B · Barrido pintado** en el salpicadero. Más barato, menos creíble.
- **Reflejos**: cambiar el panorama por el cielo de la ambientación cambia el aspecto ya validado de las tres cabinas. Mejor fuera, o como decisión aparte.
- La cabina también ignora el ambiente: de día y de noche está igual de iluminada. Se queda así (sección 4).

### 3.3 Reflejos del casco
Las sondas de la pista están cada 250 m y se capturan una vez. Abrirlas al casco quitaría el reflejo del cielo cerca de ellas y podría dar saltos entre una y otra. **Recomendado: dejar el cielo fuera del túnel**, y que los postes se vean como brillo de sus luces reales.

### 3.4 Sombra de contacto
- Las **siluetas ya existen** (`hull_<nave>_shadow.png`), con tamaño y centro en el manifiesto: VECTOR 7,7 × 9,7 m, BLADE 5,6 × 11,2, HAMMER 7,4 × 9,2 (con el margen del desenfoque).
- **La maqueta y `efectos-8` no coinciden**: elipse de 6,4 × 9,6 m, 95 % de noche y × 0,75 de día, crece × (1 + h/5) y se va a 9 m; frente a silueta, 62 %, crece × (1 + 0,14·h) y se va a 5 m. **Propuesta: silueta con la fuerza y la altura de la maqueta.**
- **A · Plano oscuro por nave (recomendada)**, 2,5 cm sobre la superficie visual. Oscurece también los reflejos del suelo mojado. A vigilar: los pianos, que tienen relieve.
- **B · En los shaders del suelo y los pianos**, con `vectory_ships`. Se adapta al relieve, pero faltan el giro y la altura, y son 8 naves por píxel de suelo.
- De noche, lejos de los postes, el centro de la pista está casi negro: la sombra **apenas se verá** ahí. Bajo un poste se sumará a la sombra real. En cabina, la tuya no se dibuja.

## 4. Decisiones

**Del usuario (2026-12-23):**
1. **Luces propias de noche a la mitad** (`HullLights` 1 en n1 y n2, de partida).
2. **El sol y la luna dan en los cascos**, tuyo y rivales: en cada ambientación tiene que notarse claramente la luz que toca. Las luces propias se reajustan por ambientación para que no lo tapen ni se quemen los cascos. Dentro del túnel el sol ya se apaga (`TunnelEnvironment`). El de la pista no vale tal cual: en d3 la barrera daría 34 m de sombra sobre las naves (spec, 2.1).
3. **Los rivales reciben todo**: sol, postes, sombra y también la **luz del labio, discreta**, según lo cerca que estén de la barrera.
4. **Cabina: solo las luces al pasar** (postes, túnel y labio). Su ambiente, sus reflejos y su luz principal no cambian.

**Consecuencia de la 3** (cambia 3.1 A): además de las dos luces de tu nave, **una por rival** en el lado de su barrera más cercana, de alcance corto y con la intensidad según la distancia: hasta 9 luces sin sombra. Como los rivales comparten capa, la de uno puede rozar al de al lado. Hay que medirlo con la parrilla completa.

**Propuestas, sin confirmar:** meta, checkpoints y semáforo, sin luz real; el destello de los choques sí alumbra los cascos (solo es cambiar la máscara).

## 5. Límites y trampas

- Los rivales comparten capa (`RivalLayer`): no se puede alumbrar solo a uno por máscara.
- Fuera el holograma del menú, el selector y el fantasma: que nada de esto los cambie.
- Nada de cambiar shaders ni `ShadowEnabled` en carrera: luces fijas y solo valores.
- Al recolocar la nave, parpadea translúcida: en las capturas automáticas hay que esperar a que pase.
- **Etapas propuestas**: 1) sol y postes en los cascos, y luces propias por ambientación; 2) labio en tu casco y en los rivales; 3) sombra de contacto; 4) cabina; 5) cierre y medida.
- **Límite de coste propuesto**: +0,5 ms en total, medido por tramos como en los postes, y sin más frames lentos.
- **Sin comprobar**: BLADE y HAMMER, n2, d1 y d3 a la vista, el sol en el casco y las luces espejo de la cabina.
