# VECTORY — Spec: Sonido 2b · Petardeo con bola de fuego

Versión 1.0 · 2026-12-01 · Estado: **definido, listo para implementar**

Spec corta que **sustituye los efectos visuales** de la spec `sonido-2-gas-freno` (sección 6). El fogonazo, el vapor del soplido y el brillo magnético **no convencieron** y se quitan. En su lugar, cada **golpe del petardeo** saca una **bola de fuego** en la boca de la tobera, con un destello y un reflejo en la pista, **a la vez** que su sonido.

El **sonido** de la spec 2 (soltar gas y frenar) **no cambia**. Las **toberas** y el **retroempuje** tampoco se tocan.

Maqueta de referencia: **`petardeo-visual.html`** («Vector petardeo visual»), con **BOLA DE FUEGO**, **REFLEJO · SÍ**, **tamaño 100 %** y **brillo 100 %**. Los valores de esta spec son los de la maqueta. **Si algo no cuadra, manda la maqueta** y se avisa. Las funciones de referencia son `fireball`, `glow` y la parte de `spawn` del reflejo. La pista, la nave de líneas, la llama cian, la conducción y la cámara de la maqueta son aproximadas: no son parte de esta spec. El bloom de la maqueta (fuerza 0,7, radio 0,5, umbral 0,82) hace el papel del **glow** de Godot.

Rama: `feature/audio-gas-brake`, la misma de la spec 2: esta spec es su **etapa 3**. Versión: la **minor** de la spec 2 (0.31.0), en el commit de la bola de fuego.

Todo lo demás del documento maestro sigue aplicando. Nada de destellos a pantalla completa.

---

## 1. Resumen

- **Se quitan**: el fogonazo (6.1 de la spec 2), el vapor del soplido (6.2), el brillo magnético bajo la nave y la franja azul de cabina (6.3), y sus parámetros y pruebas.
- **Se añade**, por cada golpe del petardeo, en la boca del golpe:
  - una **bola de fuego** turbulenta que revienta y se deshace de blanco a naranja y a rojo en **0,2 s**;
  - un **destello** naranja que dura **0,12 s**;
  - un **reflejo** naranja en la pista, bajo la boca, que dura **0,25 s**.
- Los golpes salen de los **mismos eventos** que el sonido (sección 3 de la spec 2): misma boca, misma fuerza `a`, mismo frame.
- Solo **tu nave**, como en la spec 2.
- Etapas:
  - **0** · Inventario.
  - **1** · Quitar los efectos viejos (no llegaron a commitearse: se descartan, y se quita `mi`).
  - **2** · Bola de fuego.

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Si la **etapa 3 de la spec 2** (efectos visuales) llegó a implementarse, y qué nodos, materiales, parámetros y pruebas dejó. Si no se implementó, la etapa 1 de esta spec se salta.
2. Cómo llegan hoy los **golpes** del petardeo a la parte visual (evento con boca y fuerza `a`).
3. Cómo se hace en el proyecto un **shader espacial con ruido** (por ejemplo, la llama de `efectos-5-toberas`), para reutilizar su ruido fbm si es el mismo que el de la sección 4.3.
4. A qué altura queda la **pista** bajo las bocas de cada nave, para el reflejo.
5. Cómo se lee el ajuste **PARTICLES**.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Etapa 1 · Quitar los efectos viejos

1. Se borran el **fogonazo**, la **nube de vapor**, el **plano magnético** bajo el casco y la **franja azul** de cabina, con sus nodos, materiales y texturas.
2. Se borra de la lógica de eventos la **intensidad magnética** `mi`, que solo usaban esos efectos. `brS` y `mgT` se quedan, porque los usa el **sonido** del freno magnético.
3. Se quita el bloque «Gas y freno» del objeto de ajustes de efectos y las pruebas 12–14 de la spec 2.
4. El sonido de soltar y frenar sigue **exactamente igual**.

## 4. Etapa 2 · Bola de fuego

### 4.1 Cuándo y dónde

- Por cada **golpe** (evento de la spec 2, 3.2), en el **mismo frame**: una bola de fuego, un destello y, si toca, un reflejo, en la **boca** del golpe.
- Van **colgados de la nave**: se mueven con ella.
- Fuerza del golpe: `a` (0,5–1), la misma que su sonido.
- Si coinciden varios golpes, cada uno tiene los suyos. Se usa un **grupo reutilizable** de 6 bolas, 6 destellos y 6 reflejos por nave; si se agotan, se recicla el más viejo.

### 4.2 Bola de fuego: forma y vida

- **Malla**: una esfera de radio 1 con bastantes vértices (en la maqueta, un icosaedro de subdivisión 4, 2562 vértices). Una sola malla compartida.
- **Sitio**: **0,45 m** por detrás de la boca, en su eje.
- **Vida**: **0,2 s**. Con `k` = edad / 0,2 (de 0 a 1).
- **Radio**: (0,3 + 0,85 × (1 − (1 − `k`)³)) × (0,7 + 0,3·`a`) × tamaño, con tamaño = **1**. Se abre rápido y frena.
- Cada bola tiene su **semilla** al azar (0–50) y su **reloj** propio `τ`, en segundos, que empieza en 0.
- Caja de recorte grande o recorte desactivado, porque el shader la deforma.

### 4.3 Bola de fuego: shader

Espacial, **sin luz** (`unshaded`), mezcla **aditiva**, **sin escribir profundidad** (sí la lee), una cara.

**Ruido** (el `NOISE` de la maqueta), sobre 3D:
- `hash(p)`: p = fract(p × 0,3183099 + 0,1); p ×= 17; fract(p.x · p.y · p.z · (p.x + p.y + p.z)).
- `noise(x)`: ruido de valor con interpolación suave f²·(3 − 2f) entre las 8 esquinas.
- `fbm(p)`: 4 octavas; amplitud inicial 0,5, cada octava p × 2,02 y amplitud × 0,5.

**Vértices**:
- `n` = fbm(posición × 2,2 + semilla + (0; 0; `τ` × 3)).
- posición ← posición + normal × (`n` − 0,5) × **0,7**. La bola sale abultada y turbulenta.
- Se pasan al fragmento la posición sin deformar `vP`, la normal y la dirección a la cámara.

**Fragmento**:
- `n` = fbm(`vP` × 3 + semilla × 1,7 + (0; 0; `τ` × 4)).
- **Deshacerse**: `al` = smoothstep(`k` × 0,95; `k` × 0,95 + 0,18; `n`). Se va comiendo desde lo más flojo del ruido.
- **Borde suave**: `rim` = |N · V|^1,2.
- **Temperatura**: `kk` = clamp(1,2·`k` + (0,6 − `n`) × 0,8; 0; 1).
- **Color**: mezcla de **blanco caliente (1; 0,92; 0,75)** a **naranja (1; 0,45; 0,1)** con smoothstep(0; 0,5; `kk`), y de ahí a **rojo oscuro (0,55; 0,08; 0,02)** con smoothstep(0,5; 1; `kk`).
- **Salida**: color × (1,8 × (1 − `k`) + 0,3) × `a` × brillo × `al` × `rim`, con brillo = **1**.

### 4.4 Destello

- Un sprite redondo que mira a la cámara, **0,35 m** por detrás de la boca. Textura radial: blanco en el centro, 55 % de opacidad al 25 % del radio y transparente en el borde.
- **Vida**: **0,12 s**. Con `k` = edad / 0,12 y `f` = e^(−4·`k`).
- **Tamaño**: 1,6 × (0,6 + 0,8 × (1 − `f`)) m × tamaño.
- **Color**: (1; 0,55; 0,2) × 1,5 × `f` × `a` × brillo. Aditivo, sin luz.

### 4.5 Reflejo en la pista

- Un plano **horizontal** sobre la pista (a **2 cm**), bajo la boca y **0,6 m** por detrás de ella, de **3,2 m de ancho × 4,8 m de largo** × tamaño, con la misma textura radial.
- **Vida**: **0,25 s**. Con `k` = edad / 0,25 y `f` = e^(−4·`k`).
- **Color**: (1; 0,45; 0,12) × 0,9 × `f` × `a` × brillo. Aditivo, sin luz.
- Con la nave en el aire (crestas), el plano sigue en la pista bajo la boca. Si eso es complicado, se queda a la altura de vuelo normal y se apunta.
- Con PARTICLES en **LOW**, no sale.

### 4.6 Glow y ajuste

- Se ajusta a ojo con el **glow** del juego para que se vea como la maqueta, y se apunta. Si hace falta, se toca el **brillo** (no el shader).
- En **cabina** no se ve nada de esto: el casco no se dibuja y el reflejo queda detrás.

## 5. Parámetros en el Inspector

En el objeto de **ajustes de efectos**, un bloque **«Petardeo»**:

| Parámetro | Valor |
|---|---|
| Tamaño | 1 |
| Brillo | 1 |
| Reflejo en pista | sí |
| Bola: vida / distancia a la boca / radio | 0,2 s / 0,45 m / (0,3 + 0,85·(1 − (1 − k)³)) × (0,7 + 0,3·a) |
| Bola: deformación / brillo | 0,7 / 1,8·(1 − k) + 0,3 |
| Colores | blanco (1; 0,92; 0,75) · naranja (1; 0,45; 0,1) · rojo (0,55; 0,08; 0,02) |
| Destello: vida / distancia / tamaño / color | 0,12 s / 0,35 m / 1,6 m / (1; 0,55; 0,2) × 1,5 |
| Reflejo: vida / distancia / tamaño / color | 0,25 s / 0,6 m / 3,2 × 4,8 m / (1; 0,45; 0,12) × 0,9 |
| Grupo por nave | 6 |

## 6. Arquitectura

Respetar la estructura de carpetas y namespaces actual:

- **Efectos del petardeo** (puro, uno por nave): recibe los golpes del frame (boca y `a`) y lleva la vida de cada bola, destello y reflejo: `k`, radio, tamaño, color y semilla. Recicla el más viejo si se agota el grupo.
- **Nodos de Godot** (solo dibujan): la malla con el shader de la bola, el sprite del destello y el plano del reflejo, colgados de la nave. Sin reglas dentro.
- La lógica de eventos de la spec 2 no cambia, salvo quitar `mi` (sección 3).

## 7. Pruebas

### Pruebas unitarias mínimas

1. Un golpe crea una bola, un destello y un reflejo en su boca, con su `a`.
2. Bola: radio al nacer 0,3 × (0,7 + 0,3·`a`); a `k` = 1, 1,15 × (0,7 + 0,3·`a`). Se quita a los 0,2 s.
3. Destello: tamaño 0,96 m al nacer y fuerza e^(−4) al final. Se quita a los 0,12 s.
4. Reflejo: se quita a los 0,25 s. Con PARTICLES LOW o el reflejo apagado, no nace.
5. Con 8 golpes seguidos, nunca hay más de 6 bolas vivas: se recicla la más vieja.
6. Recolocación: no queda ninguna bola, destello ni reflejo.
7. Pausa: nada avanza.
8. Las pruebas de sonido de la spec 2 (1–11) siguen pasando, salvo las de `mi`, que se quitan.

Las demás pruebas del proyecto siguen pasando.

### Prueba manual

**Etapa 1 · Quitar**
1. Soltar el gas y frenar: ni fogonazo, ni vapor, ni brillo bajo la nave, ni franja azul en cabina.
2. El sonido de soltar y frenar, igual que antes.

**Etapa 2 · Bola de fuego**
3. TIME TRIAL, persecución, a más de 150 km/h, frenar o soltar el gas: cada golpe del petardeo saca una bola de fuego en una boca, **a la vez** que su sonido.
4. La bola revienta blanca, pasa a naranja y a rojo y se deshace en unas décimas.
5. Debajo, un resplandor naranja en la pista con cada golpe.
6. Volver a pisar: se cortan los golpes y las bolas.
7. Cabina: no se ve nada.
8. PARTICLES en LOW: bolas sí, reflejo no.
9. Las toberas y el retroempuje, exactamente como antes.
10. Comparar con la maqueta (BOLA DE FUEGO, persecución y cerca, en LENTO) y ajustar el glow. Apuntar los valores.
11. Mirar los fps en PC y Android frenando y soltando a menudo.

## 8. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Quitar** | Sección 3. Como los efectos viejos no se commitearon, va en el mismo commit que la etapa 2 | Prueba 8 · Prueba manual 1–2 |
| **2 · Bola de fuego** | Secciones 4 y 5 · versión | Pruebas 1–8 · Prueba manual 3–11 · Commit `feat:` |

No se empieza una etapa sin validar la anterior.

## 9. Fuera de alcance

- Petardeo y bolas de fuego en los **rivales**.
- Cualquier efecto visual del **soplido** o del **freno**: se quitaron y no se sustituyen.
- Cambios en el sonido, las toberas o el retroempuje.
