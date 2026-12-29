# VECTORY — Spec: Naves 7 · Idle

Versión 1.0 · 2026-12-29 · Estado: **definido, listo para implementar paso a paso**

Primera spec de la **mejora de la nave** (idle → movimiento → colisiones → velocidad → choques). Hoy la nave parada está clavada a 2 m y solo se mueven las llamas de las toberas. Desde esta spec, parada o casi parada:

1. **flota** con un movimiento propio de cada nave;
2. la sostienen **thrusters verticales**, con **vapor** a ráfagas, que salen de cuatro **bocas de sustentación** modeladas en la panza;
3. **suena**: un zumbido de flotar, las llamas y los soplos de vapor.

**Es un sistema genérico.** El código, los shaders, el sonido y la boca son los mismos para todas las naves. Cada nave solo aporta **datos**. Una nave futura se hace rellenando su ficha (sección 3), sin código nuevo.

- **Maqueta**: `designs/naves-idle.html` («VECTORY · Idle de las naves»), con lo elegido puesto: **Vapor + thrusters**. Lleva los tres cascos reales y el sonido. Los repulsores y las variantes sueltas están solo para comparar.
- **Funciones de referencia**: `idle`, `event`, `under`, `vent`, `stepSmoke`, `liftMouth`, `pump`; en el sonido, `CORE`, `voice` y `snd`.
- **Orden de mando**: **1) esta spec, 2) la maqueta**. Si algo no cuadra, el agente avisa antes de seguir. La pista, la ciudad, las luces, la conducción y la cabina de la maqueta son aproximadas y **no** son parte de la spec.
- **Se apoya en**: `cascos-3d-*`, `efectos-4-humo-danos`, `efectos-6-toberas`, `efectos-8-luces`, `circuito-luz-naves`, `sonido-3`, `sonido-4`, `sonido-5` y sus apartados del historial.
- **Rama**: `feature/ship-idle`, desde `develop`. Versión **0.49.0** en la etapa 2 (la 1 no cambia el juego de forma visible salvo las bocas); el tercer número sube en las siguientes.

---

## 0. Decisiones

### 0.1 Del usuario

| Tema | Decisión |
|---|---|
| Movimiento | El de la maqueta en las tres naves: VECTOR nerviosa, BLADE casi quieta con microcorrecciones, HAMMER pesada y lenta |
| Debajo | **Vapor y thrusters a la vez en las tres**, y **genérico para las naves futuras** |
| Bocas | Las **modela Tresde** en Blender |
| Motor | El motor en parado de la maqueta le gusta: así tiene que sonar el idle (6.2) |
| Cuándo | En la parrilla y siempre que se esté casi parado. Se apaga al coger velocidad |
| Aparte | El rastro de polvo, agua o vapor según la ambientación es **otra feature** y no entra aquí |

### 0.2 Propuestas de esta spec (el usuario las puede cambiar)

- El color de la llama de sustentación es un dato de cada nave: azul en VECTOR, verde en BLADE y naranja en HAMMER, como en la maqueta.
- Con daño 2 y 3, la nave se escora, pega tirones y le falla una boca (solo RACE).
- En cabina se nota el **35 %** del movimiento.
- En el aire (saltos) las bocas se apagan.

### 0.3 Lo que no cambia

**Nada de física.** El movimiento va **solo en el casco dibujado** (`_ship`). La posición, el rumbo, la altura de vuelo, las colisiones, la IA, el equilibrio, los récords y los fantasmas no se tocan.

## 1. Etapa 0 · Inventario (Allan)

Informe corto, sin cambiar nada. **Se avisa de cualquier pega antes de la etapa 1.**

1. **Qué cuelga de `_ship`** y qué se mueve con él: luces de la nave, focos y manchas de los faros, halos, focos del humo de daños, llamas, estelas, cono de vapor. Qué lee `HullTransform`. Decir si algo queda raro con ±13 cm y ±2°.
2. **Sombra de contacto** (`ContactShadows`): el historial dice que sale de la nave dibujada. Confirmar que sigue el vaivén, y que su opacidad no parpadea con el temblor de VECTOR.
3. **Cabina 3D**: dónde sumar el 35 % (`Cockpit.SetEffects`, `CockpitCameraMotion`, `_cockpit.Position`) sin duplicar el movimiento, y qué hace la copia del morro.
4. **Paso de física a 60 Hz**: el casco se coloca en `_PhysicsProcess`. El temblor de 6,7 Hz y el muelle de BLADE se tienen que ver suaves a 144 Hz. Si no, el idle se calcula en `_Process`, como `ThrusterFlames`.
5. **Contrato de los cascos** (`HullContract`, `HullPieces`, `LampPieces`) y de los manifiestos: qué hay que ampliar para las piezas y vacíos nuevos.
6. **Vapor**: si conviene ampliar el `MultiMesh` de `CollisionEffects` o hacer uno propio con el mismo sistema. Los límites, en 5.4.
7. **Calor**: si el plano de calor de `ThrusterFlames` sirve tal cual para las bocas.
8. **Sonido en parado**: con el juego de hoy a 0 km/h, qué capas suenan y a qué nivel, por nave (6.2).
9. **Luces reales**: cuántas hay en la parrilla con 8 naves. El historial de los faros avisa de que **las que se mueven son lo caro**.
10. **Medida de referencia**: sección 8.

## 2. Etapa 1 · Bocas de sustentación en Blender (Tresde)

### 2.1 Una pieza común

Una sola boca, en un módulo nuevo **`art/blender/lib/lift_nozzle.py`**, que usan `hull_vector.py`, `hull_blade.py` y `hull_hammer.py`, y que usarán los cascos futuros. Se modela **a radio 1** y cada nave le pone su escala `r`.

Eje vertical (−Y es hacia la pista), de fuera adentro, en unidades de `r`:

| Parte | Radio | Altura | Material |
|---|---|---|---|
| **Faldón** | 1,72 | del asiento hacia arriba, hasta meterse en la piel | `M_LiftHousing` |
| **Collar** biselado | 1,72 → 1,64 → 1,42 → 1,36 | 0 → −0,10 → −0,12 → −0,06 | `M_LiftHousing` |
| **Ranura anular del vapor** | 1,36 a 1,12 | fondo a +0,20 | `M_LiftInner` |
| **16 álabes** en la ranura | centrados en 1,24 | 0,20 de alto, 0,035 de grueso | `M_LiftHousing` |
| **Campana** del thruster | 1,12 → 0,98 → 0,78 → 0,55 → 0,42 | −0,10 → −0,18 → +0,14 → +0,34 → +0,40 | `M_LiftBell` |
| **Garganta** | 0,42 | tapa a +0,39 | `Lift_*_Glow` (emisiva) |
| **8 tornillos** en el collar | en 1,54 | sobresalen 0,025 | `M_LiftBell` |

- La campana sobresale **0,06 `r`** por debajo del collar.
- **Acabado de primera**, no una pieza de la maqueta: biseles con weighted normals, doble labio en la campana, nervios de refuerzo por dentro, anillo de calor (metal azulado) en el borde, juntas en el collar y hollín hacia la popa. 64 lados en lo redondo.
- **Carácter por nave** solo con materiales y remates, sobre la misma pieza: VECTOR, aluminio y carbono; BLADE, gunmetal con el collar en su verde de panza; HAMMER, acero y titanio con tornillos más gordos y desgaste. Se reutilizan los materiales y las texturas de cada casco siempre que se pueda.

### 2.2 Dónde van

Medido sobre los `.glb` del juego, con el collar entero apoyado en la piel. En los ejes de la nave (morro en −z). Siempre por parejas, con la x cambiada de signo:

| Nave | `r` | Delanteras (x; z) | Asiento y | Faldón | Traseras (x; z) | Asiento y | Faldón |
|---|---|---|---|---|---|---|---|
| **VECTOR** | 0,15 | 0,36; −1,60 | −0,233 | 0,24 | 1,55; 1,55 (bajo el ala) | −0,077 | 0,07 |
| **BLADE** | 0,12 | 0,30; −2,20 | −0,077 | 0,10 | 0,60; 1,40 | −0,100 | 0,04 |
| **HAMMER** | 0,21 | 1,90; −2,10 (bajo el canard) | −0,026 | 0,04 | 0,50; 1,50 | −0,338 | 0,23 |

- El **asiento** es el punto más bajo de la piel bajo el collar. El **faldón** es lo que tiene que subir para cubrir toda la curva, más 2 cm dentro de la piel.
- Donde el faldón es largo (delanteras de VECTOR, traseras de HAMMER), **se carena**: el lado que queda alto se funde con la panza hacia la popa en vez de verse un tubo cortado.
- Si una boca corta una pieza del casco (patines, placas, juntas de carbono), **se avisa** con la captura y una posición alternativa.
- **Nada baja de la y mínima del casco**: `BellyY`, las cajas de colisión y las siluetas de la sombra **no cambian**. Con estas medidas, lo más bajo es −0,260 (VECTOR), −0,122 (BLADE) y −0,376 (HAMMER), por encima de su `BellyY`.

### 2.3 Piezas, vacíos y manifiesto

Por boca, con `FL`, `FR`, `RL`, `RR` (delantera/trasera, izquierda/derecha):

- Piezas: `Lift_FL_Housing`, `Lift_FL_Bell`, `Lift_FL_Inner` y `Lift_FL_Glow`.
- Vacío **`Lift_FL_Point`** en el centro de la boca, a la altura del labio, con `forward` (0; −1; 0).
- El manifiesto gana una lista **`lift`**: por boca, nombre, posición, `r` y radio de la ranura (1,24 `r`).
- `Lift_*_Glow` va como luz con el tipo nuevo `lift`: ni titila con el daño como las demás ni la toca el realce.
- La lista admite **de 2 a 8 bocas**: una nave futura no tiene por qué llevar cuatro.
- **Límite**: 5.000 triángulos por boca. Si no cabe, se avisa con la cifra antes de simplificar.
- Dos ejecuciones dan el mismo `.glb` y el mismo manifiesto. La copia del morro de las cabinas **no** lleva las bocas.

### 2.4 Capturas

De cada nave: panza entera, una boca delantera y una trasera de cerca, y a ras de pista. **El usuario las valida** antes de seguir.

## 3. Ficha de cada nave: `IdleProfile`

Datos puros en el perfil visual (`ShipVisualProfile.Idle`). Es lo único que hay que escribir para una nave nueva:

| Campo | VECTOR | BLADE | HAMMER | Por defecto (nave nueva) |
|---|---|---|---|---|
| `Sway` (ondas) | 4.2 | 4.3 | 4.4 | las de VECTOR × 0,6 |
| `Corrections` | no | sí | no | no |
| `SinkCycle` | no | no | sí | no |
| `LoadGain` | 7 | 14 | 5 | 8 |
| `VaporStyle` | soplos | con la corrección | con el empujón | soplos |
| `VaporSize` | 1 | 0,75 | 1,55 | 1 |
| Llama: fuera / núcleo | `#36A4FF` / `#D9F4FF` | `#7DFFB0` / `#EFFFF4` | `#FF7A1E` / `#FFE6B8` | los de sus toberas |
| Zumbido | 98 Hz | 147 Hz | 55 Hz | 98 Hz |

Las bocas (posición y `r`) **no** se escriben aquí: salen del manifiesto. Una nave sin `lift` en su manifiesto flota, pero no enseña nada debajo.

## 4. Etapa 2 · Movimiento (Kody)

### 4.1 Reglas comunes

- `IdleMotion` (puro), uno por nave. Da: subida `y`, lateral `x`, ladeo `r`, cabeceo `p`, guiñada `w`, y los sucesos `Puff`, `Correction(lado)`, `Lift` y `Drop`.
- **Cuánto**: `k = 1 − smoothstep(40, 140, km/h)`. Al frenar hasta casi parar, vuelve con **τ 0,35 s**: no aparece de golpe.
- Se **suma** a lo que ya hay en `ApplyShipVisual` y `RivalShip.ApplyTransform` (inclinación al girar, compresión del aterrizaje, vibración del piano).
- Cada nave empieza en una **fase distinta**, sacada de su número de participante. En la parrilla no hay dos a la vez.
- Usa el tiempo de la carrera: la **pausa** lo congela. **Recolocar** lo reinicia sin salto.
- `seno(f)` = sin(2π·f·t + fase). Grados y centímetros.

### 4.2 VECTOR

| Eje | Valor |
|---|---|
| Subida | 5 cm × seno(0,86) + 2 cm × seno(1,93) + 0,6 cm × `q` × seno(6,7) |
| Ladeo | 1,25° × seno(0,61) + 0,5° × seno(1,47) + 0,12° × `q` × seno(7,9) |
| Cabeceo | 0,65° × seno(0,86) + 0,3° × seno(1,71) |
| Guiñada | 0,35° × seno(0,37) |
| Lateral | 2 cm × seno(0,61) |

`q` = 0,6 + 0,4 × seno(0,13): el temblor va y viene. Cada boca da un soplo cada **0,55–1,30 s**, más seguido cuanto más carga (÷ (0,6 + `L`)), de **0,13–0,22 s**.

### 4.3 BLADE

- **Deriva** `d`: va poco a poco de 0 a ±1 durante **1,7–3,6 s** (al azar). Al acabar, salta `Correction` y vuelve a 0 con un muelle: ω = 15 y amortiguación 0,42 durante 0,6 s, y después ω = 3. Un 60 % de las veces cambia de lado.
- Ladeo −1,7° × `d`; lateral 7 cm × `d`; guiñada 0,5° × `d`.
- Subida 1,4 cm × seno(0,31) − 1,2 cm × |`d`|. Cabeceo 0,18° × seno(0,23).
- La corrección da un soplo de **0,17 s** solo en las bocas del **lado hacia el que se iba**.

### 4.4 HAMMER

- Ciclo de **3,3 s**: el primer **62 %** se hunde y el resto la levantan. Al empezar a subir salta `Lift`, con un soplo de **0,95 s** en las cuatro bocas.
- Subida: de +4,5 a −8,5 cm, con entrada y salida suaves, más 0,6 cm × seno(2,3).
- Cabeceo: de +0,4° a −0,75°. El morro baja antes que la cola.
- Ladeo 1,5° × seno(0,17) + 0,25° × seno(0,9). Guiñada 0,3° × seno(0,11).

### 4.5 Carga de cada boca

`h` = altura de la boca respecto a su reposo, con la subida, el ladeo y el cabeceo de la nave. `L` = limitar(0,5 − `h` × `LoadGain`; 0,12; 1,25), suavizado a 18/s. **La boca que baja, empuja más.** `L` manda en la llama, la luz y el sonido.

### 4.6 Daño (solo RACE)

| Nivel | Movimiento | Escora | Tirones |
|---|---|---|---|
| 1 | × 1,15 | 0,5° | — |
| 2 | × 1,35 | 2,4°, 3 cm más baja | uno cada 2,6–5 s |
| 3 | × 1,6 | 4,6°, 9 cm más baja | uno cada 0,9–2,3 s |

- **Tirón** (`Drop`): impulso hacia abajo de 0,75 m/s (nivel 2) o 1,35 m/s (nivel 3) con un muelle (46; 7), y las bocas responden con un soplo de 0,3 s.
- La boca **trasera izquierda** falla a ratos y se queda al 8 %: pocas veces en el nivel 2 y casi la mitad del tiempo en el 3.
- El azar sale de un generador inyectado, con semilla por nave.

### 4.7 Cabina

- El **35 %** de subida, lateral, ladeo, cabeceo y guiñada, en la cámara de tu nave, × **COCKPIT SHAKE** de SETTINGS.
- El HUD de vueltas, tiempos y posición no se mueve.

## 5. Etapas 3 y 4 · Thrusters y vapor (Kody)

### 5.1 Cuánto y cuándo

- `fx = 1 − smoothstep(20, 110, km/h)`, con la misma vuelta suave que 4.1.
- **En el aire**, `fx` baja a 0 con τ 0,1 s.
- Tu nave en **cabina**: las llamas no se dibujan; el vapor que queda fuera, sí, **nunca delante de la cámara** (se apaga a menos de 2 m).
- **Atravesable** tras recolocar: con la opacidad del casco. **Fantasma, menú, holograma y naves de prueba**: nada.

### 5.2 Llama (etapa 3)

- Una por boca, de la campana hacia abajo. Se reutiliza la malla y, si se puede, el shader de `ThrusterFlames`, con un perfil propio.
- Potencia `T` = `fx` × (0,35 + 0,75·`L` + 0,55 si hay soplo).
- **Largo** = mín(0,35 + 1,25·`T`; **1,6 m**), y nunca más que la distancia a la pista menos 0,15 m. Titila un ±8 %.
- **Ancho**: 0,85 `r` en la boca y un tercio en la punta. Diamantes cortos cerca de la boca, ruido que corre hacia abajo y los colores de 3.
- La coordenada del largo se **acota a 0–1** en el shader (trampa conocida: con MSAA salían manchas blancas; en la maqueta también pasó).
- **Garganta** (`Lift_*_Glow`): color del núcleo × 3,2·`T`.
- **Calor**: el plano de `ThrusterFlames`, por debajo de la boca, más suave que el de las toberas y con sus mismas reglas de distancia y PARTICLES.

### 5.3 Luz

- **Una luz real por nave**, no por boca: `OmniLight3D` a 0,75 m de la pista, bajo el centro, sin sombra, alcance 14 m, energía según la suma de las `T`, × 0,45 de día. Alumbra el **suelo y la panza**.
- **Solo tu nave y los 3 rivales más cercanos** a la cámara. Entran y salen con fundido, nunca de golpe. Los demás, solo llama y garganta.
- Con `fx` a 0, la luz se oculta.

### 5.4 Vapor (etapa 4)

Sale por la **ranura anular**, repartido en círculo a 1,24 `r`.

| | De fondo | En un soplo |
|---|---|---|
| Bocanadas por segundo y boca | 6 (HAMMER, 5) | 170 (HAMMER, 95) |
| Velocidad hacia abajo | 1,6 m/s | 9 m/s (HAMMER, 7), entre × 0,75 y × 1,15 |
| Radio al nacer | 0,12 m × `VaporSize` | 0,13 m × `VaporSize` |
| Vida | 1,5 s | 1,7 s × √`VaporSize` |
| Opacidad | 0,20 | 0,60 |

- Radio × 0,7–1,3 y vida × 0,6–1,3 al azar. Dispersión lateral de ±0,55 m/s.
- **Baja, pega y se abre**: al llegar a **0,32 m** de la pista pierde la velocidad vertical y sale hacia los lados, en cualquier dirección, a 0,31–0,81 veces la que llevaba. Después sube despacio (0,22 m/s).
- Freno del aire: 0,9/s cayendo y 2,3/s a ras de suelo. **Crece** hasta 3,2 veces cayendo y 6,2 a ras de suelo, con (edad/vida)^0,6. **Opacidad** × (1 − edad/vida)^1,5. `edad/vida` se **limita a 1** antes de la potencia (en la maqueta daba píxeles inválidos).
- **Se queda en el mundo** y hereda el 90 % de la velocidad de la nave. Sigue la superficie en peraltes y crestas.
- Se funde con el suelo en los últimos 30 cm. Textura de nube (`CloudTexture`), color blanco frío × la luz de la ambientación. **La llama lo tiñe** a menos de ~1 m: es lo que más viste, no se quita.
- **PARTICLES**: 25 / 50 / 100 % de bocanadas.
- **Distancia**: rivales a más de 60 m, la mitad; a más de 150 m, nada.
- **Máximo 1.200** bocanadas vivas en total. Si se llena, se deja sin emitir a los más lejanos, nunca a tu nave. En `MultiMesh` con búfer fijo, ordenadas, como el humo de daños.

## 6. Etapa 5 · Sonido (Kody)

Todo pasa por lo que ya tiene cada nave: **cabina** (`CabinFilter`), **eco del túnel** y pausa. Los valores son los de la maqueta (`CORE`, `voice` y `snd`), pasados a C# con las reglas de `sonido-9` 2.1. **Ojo**: en Web Audio, la Q de los paso bajo y paso alto va en **dB** (0,7 → 1,08 lineal).

### 6.1 Capas nuevas

**Zumbido de flotar** (`HoverHum`)

- Dos osciladores a la nota de la nave, desafinados −5 y +6 cents, con estos armónicos:

| Nave | Nota | Armónicos 1, 2, 3… |
|---|---|---|
| VECTOR | 98 Hz | 1 · 0,55 · 0,3 · 0,12 · 0,06 |
| BLADE | 147 Hz | 1 · 0,2 · 0,35 · 0,05 · 0,12 |
| HAMMER | 55 Hz | 1 · 0,8 · 0,6 · 0,42 · 0,25 · 0,15 |

- **Sigue el esfuerzo**, con `L` la media de las bocas: tono × (0,93 + 0,14·`L`), paso bajo a 260 + 620·`L` Hz y ganancia `k` × (0,025 + 0,07·`L`), × 1,5 en HAMMER.

**Thrusters** (`LiftJet`, continuo)

- Ruido blanco por un paso banda de (300 + 260·`L`)/`n`^1,4 Hz (Q 0,55), más otro de 1500 Hz (Q 0,7) al 35 %, más ruido marrón por un paso bajo de 260 Hz × 1,5. Todo ondula despacio con ruido marrón muy lento.
- Ganancia `fx` × (0,05 + 0,2·`L`) × `n`. `n` = 1 VECTOR, 0,85 BLADE, 1,25 HAMMER.
- **Con cada soplo**, un tirón: ruido por paso banda de 900 → 380 Hz (HAMMER, 240 → 420), ataque de 12 ms (HAMMER, 90 ms) y ganancia 0,29.

**Vapor** (`VaporPuff`)

- Por soplo: ruido por un paso banda (Q 0,8) que baja de 1,5·`f` a 0,62·`f`, y paso bajo de 6,5 kHz (HAMMER, 2,6 kHz). `f` = 2100 VECTOR, 3000 BLADE, 950 HAMMER.
- Duración: 0,17 s VECTOR, 0,20 s BLADE, 0,95 s HAMMER. Ataque de 8 ms (HAMMER, 50 ms) y cola suave.
- Cuerpo grave debajo, en ruido marrón: 420 Hz (HAMMER, 190 Hz y mucho más fuerte).
- De fondo, un siseo finísimo mientras `fx` > 0.
- **Los de VECTOR suenan como mucho cada 0,25 s**, para que no parezca una metralleta.

### 6.2 El motor en parado

En la maqueta solo suena el **soplo** del motor (`BlowCore`), con su bamboleo de 3,6 Hz, y más presente que hoy en el juego: allí va al 75 % y aquí al 30 %. Como al usuario le gusta así:

- `ik` = `k` × (1 − `g`), con `g` el gas suavizado: vale 1 parado sin gas y 0 en cuanto se acelera.
- Volumen del núcleo = mezcla(el de hoy; **0,75**; `ik`).
- Rugido grave × (1 − `ik`): en parado no suena, como en la maqueta.
- **En marcha no cambia nada**: con `ik` = 0, la salida es igual muestra a muestra que hoy. El golpe al pisar el gas, el núcleo 2 y la firma, igual que ahora.

Si en el inventario (punto 8) sale otra capa sonando en parado, se le dice al usuario antes de quitarla.

### 6.3 Rivales

- Zumbido, thrusters y vapor con sus propias bocas, su distancia, su lado y su Doppler, × 0,5, dentro del volumen de grupo (`RivalVoiceGroup`): la parrilla no puede sonar a suma de ocho.
- Los soplos de vapor, solo de los **3 más cercanos**.
- Su motor en parado **no cambia**.

### 6.4 Volúmenes en el Inspector

`IdleHum`, `IdleJet`, `IdleVapor` (100 %), `IdleCore` (0,75) y `RivalIdle` (0,5). Los finales, de oído del usuario.

## 7. Arquitectura

| Pieza | Tipo | Qué hace |
|---|---|---|
| `IdleProfile` | Datos | Ficha de la nave (3) |
| `IdleMotion` | Pura | Movimiento, sucesos y daño (4). `Update`, `Reset` |
| `LiftNozzle`, `LiftState` | Puras | Bocas del manifiesto, carga `L`, soplos y potencia `T` |
| `VaporField` | Pura | Bocanadas: caída, golpe con la pista, vida y límites (5.4) |
| `LiftThrusters` | Nodo, hijo de `Spaceship` | Llamas, gargantas, calor y luz |
| `VaporView` | Nodo, hijo de `Main` | El `MultiMesh` del vapor de todas las naves |
| `HoverHum`, `LiftJet`, `VaporPuff` | Puras | Las voces de 6.1 |

- Ningún `if` por nombre de nave en estas clases: todo sale de la ficha y del manifiesto.
- Un grupo **«Idle»** en el Inspector del `Player`: velocidades de apagado, `IdleAmount` (100 %), parte de cabina, intensidad de llama, luz y vapor, y los límites. Lo usan también los rivales. Los valores validados pasan al código.
- Sin basura por frame y sin cambiar de shader en carrera: lo apagado se queda a 0.

## 8. Rendimiento

- **El peor caso es la parrilla**: 8 naves paradas y todo encendido. Se mide ahí, en persecución y cabina, a 1600 × 900, sin vsync, en `n2` y `d2`, con el método de los faros (bloques de 0,4 s en orden ABBA).
- **Objetivo**: **+0,8 ms** de media en la parrilla y **+0,1 ms** en marcha. Ningún pico nuevo, tampoco en el GO ni en la primera carrera tras arrancar.
- Sonido: **+0,4 ms** por frame como mucho con las 8 naves.
- Si se pasa, se propone por este orden: menos rivales con luz, menos vapor en los rivales, calor solo en tu nave. **No se recortan el movimiento, las bocas ni lo de tu nave.**

## 9. Pruebas

### Automáticas (Texter)

1. `k` = 1 a 40 km/h y 0 a 140; `fx` = 1 a 20 y 0 a 110.
2. En 60 s, cada nave dentro de sus márgenes: VECTOR ±8 cm y ±2°; BLADE ±5 cm y ±2,5°; HAMMER de −10 a +6 cm y ±2°.
3. BLADE: correcciones separadas 1,7–3,6 s, y soplo solo en las bocas del lado correcto.
4. HAMMER: un `Lift` cada 3,3 s, al 62 % del ciclo.
5. La boca que baja tiene más `L` que la que sube.
6. Misma semilla, mismo movimiento. Con `delta` 0 no cambia nada. `Reset` no da saltos.
7. Daño: sin tirones en 0 y 1. En TIME TRIAL, siempre 0.
8. Llama: nunca más de 1,6 m ni por debajo de la pista.
9. Vapor: nunca más del máximo, ninguna bocanada bajo la superficie, valores siempre finitos.
10. Manifiestos: 4 bocas por nave en su sitio (± 1 mm), parejas simétricas, nada por debajo de `BellyY`; con 2 y con 8 bocas también funciona. Una nave **de prueba** con la ficha por defecto flota y suena sin código nuevo.
11. **La física no cambia**: el simulador de equilibrio da los mismos tiempos.
12. Sonido: con `ik`, `k` y `fx` a 0, salida igual muestra a muestra que antes. Sin basura ni valores no finitos.

### Manual (Quax y el usuario)

1. Parrilla, 5 s antes del GO: las 8 flotan, cada una a lo suyo, y se reconoce cuál es cuál.
2. Cada nave en persecución, cabina y orbital (F4), junto a la maqueta.
3. La esquina que baja aprieta su llama. El vapor pega en la pista y se abre.
4. GO a fondo: llama y vapor se apagan solos, sin corte, y el golpe del gas se oye igual que antes.
5. Frenar hasta parar en mitad de la pista: el idle vuelve suave.
6. Parada en un peralte y en una cuesta de TEST HILLS: llamas hacia abajo de la nave y vapor pegado a la pista.
7. Las 5 ambientaciones. En lluvia, reflejos en el suelo; de día, que no se queme.
8. Daño 1, 2 y 3.
9. Dentro del túnel: eco en el vapor y en las llamas.
10. Cabina durante 1 minuto parado: que no maree. COCKPIT SHAKE a 0 lo quita.
11. PARTICLES en LOW. Pausa: todo congelado. Recolocación: sin vapor viejo ni saltos.
12. TIME TRIAL: idle durante READY?; el fantasma, sin nada.
13. Sonido en parado: como la maqueta. En marcha, como siempre.

## 10. Etapas

Cada una se valida con el usuario antes de su commit.

| Etapa | Qué entra | Agentes |
|---|---|---|
| **0 · Inventario** | Sección 1. Informe, sin commit | Allan |
| **1 · Bocas** | Sección 2. Se valida con capturas | Tresde → Texter (contrato) → Quax (cargan) |
| **2 · Movimiento** | Secciones 3 y 4. **0.49.0** | Kody → Texter → Quax |
| **3 · Thrusters** | 5.1, 5.2 y 5.3, y primera medida | Kody → Texter → Quax |
| **4 · Vapor** | 5.4 y segunda medida | Kody → Texter → Quax |
| **5 · Sonido y cierre** | Sección 6, medida final y valores definitivos | Kody → Texter → Quax |

## 11. Fuera de esta spec

- El **rastro según la ambientación** (polvo, agua o vapor): feature aparte.
- El **movimiento en marcha** (inclinación, cabeceo, tirones): spec siguiente. `IdleMotion` tiene que convivir con ella.
- Colisiones, velocidad y choques.
- Que el color de la llama de sustentación salga de la pintura.
- Idle en el menú, el selector y el holograma.
- Repulsores (descartados; quedan en la maqueta).

## 12. Al cerrar

- `docs/historial.md`: valores finales, lo que se aparta de la spec y las trampas.
- `docs/arquitectura.md`: las clases de la sección 7, `lift_nozzle.py` y **«Cómo añadir el idle a una nave nueva»** en cinco líneas.
- `CLAUDE.md`: versión y última spec.
