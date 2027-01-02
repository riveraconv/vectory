# VECTORY · Historial de implementación

Lo hecho etapa por etapa, con las decisiones que se apartan de las specs, lo medido y las trampas ya resueltas. Antes de tocar un sistema, lee su apartado (busca el nombre de su spec, por ejemplo `efectos-1-choques`). Si algo de aquí contradice una spec, manda lo de aquí: son decisiones validadas por el usuario. Dentro de un apartado, lo más nuevo sustituye a lo anterior cuando lo dice ("Sustituye a lo que las secciones anteriores dicen…").

Al cerrar una etapa, se añade su apartado al final, corto: qué se hizo, en qué se aparta de la spec, lo medido y las trampas nuevas. No repitas lo que ya dice la spec.

## Base

- Hecho: nave wireframe, control arcade con derrape e inclinación, cámara de cabina y de tercera persona, circuito cerrado generado por código a partir de un `TrackDefinition`, barreras con colisiones, cabina minimalista, meta y checkpoints (cantidad en el `.tres` del circuito, 3 en `circuit_01`), vueltas, cronómetro y tiempos por sector.
- HUD hecho (posición, vuelta, tiempo, mejor vuelta, velocidad con su barra y cargas de boost), con textos en inglés (`POSITION`, `LAP`, `BEST`). Los mensajes de carrera en consola también van en inglés (`[Race] ...`). Los comentarios del código siguen en español.

## Boost por cargas

(spec `docs/boost.md` v1.1): hecho y con commit. Shift (acción de input `boost`, definida en `project.godot`; era Espacio hasta la conducción avanzada) gasta una carga: 0 al empezar, 1 cada 35 s, máximo 3. Cada carga suma +100 km/h en 0,5 s (subida), los mantiene 2 s (mantenimiento) y después pierde el exceso sobre la punta a 20 km/h por segundo. Cooldown de 10 s. Frenar corta el impulso y la carga no vuelve. En el HUD, 3 esferas encima de la velocidad: naranja con halo (disponible), naranja atenuado (en cooldown), azul (vacía). Parámetros en el grupo **Boost** del Inspector del Player (velocidades en km/h).

- El boost provisional antiguo (`BoostMaxSpeed`, `BoostAcceleration`) y la barra naranja de "BOOST" del HUD se quitaron. La barra de velocidad llega a su tope en punta + impulso (`Player.BoostedTopSpeed`).

## Ciclo de carrera

(spec `docs/carrera.md` v1.0): hecho, con tests de la lógica pura y validado por el usuario.

- Estados `PreStart` → `Running` → `Finished` (`RaceState`, en `RaceTracker`).
- Parrilla de 8 puestos detrás de la meta (impares a la izquierda y pares a la derecha y más atrás); desde los elementos del circuito, cada puesto se marca con un marco de luz y su número (ver abajo). El jugador sale de una posición aleatoria (`GridLayout.RandomOrder` con `Random` inyectado). Parámetros en el grupo **Parrilla** del Inspector del Track.
- Semáforo de 5 luces (desde los elementos del circuito, en la meta y en naranja) y cuenta atrás 5 → 1; a los 6 s, GO (visible 1 s). En la previa no hay input ni recarga del boost; el cronómetro y la recarga arrancan en el GO. Parámetros en el grupo **Salida** del Inspector de Main.
- El primer cruce de meta tras el GO no cierra vuelta; la vuelta 1 cuenta desde el GO.
- Al completar la última vuelta: cronómetro parado, sin control, boost cancelado, la nave se para sola. A los 1,5 s (grupo **Resultados** de Main), pantalla de resultados: posición (`1st / 8`), mejor vuelta con su número y mejor tiempo de cada sector con su vuelta (ver **Pausa y resultados** abajo).
- Textos de resultados en inglés (`RACE FINISHED`, `BEST LAP`, `BEST SECTORS`), como el resto del HUD, aunque la spec los da en español. El HUD muestra `POSITION 1/8`.

## Menú principal

(spec `docs/menu-principal.md` v1.2, rama `feature/menus`): hecho, con tests de la lógica pura y validado por el usuario.

- El juego arranca en el menú. Opciones RACE, CHAMPIONSHIP, TIME TRIAL, HANGAR, RECORDS, SETTINGS y QUIT: solo RACE (carga la carrera) y QUIT (cierra el juego) están activas; el resto, atenuadas con `COMING SOON`. Las opciones son una lista de `MenuOption` en `MainMenu`: activar una es cambiar `Enabled` y añadir su caso en `MainMenu.Execute`.
- Teclado: W/S o flechas (`menu_up` / `menu_down`), Enter o Espacio (`menu_accept`); Esc no hace nada. Ratón: hover selecciona y clic elige, solo en opciones activas.
- Medidas de la spec sobre 1280×720, multiplicadas por la altura base del proyecto / 720 (1080 → ×1,5). Parámetros en el Inspector de `MainMenu` (tamaños) y `MenuBackground` (cámara, rejilla, sombra).
- Fondo: la cámara mira de frente a la nave y el encuadre se desplaza con proyección frustum (`ShipScreenX` = 0,734), así la nave queda a la derecha sin girarse y el horizonte sale recto. El suelo está a la altura de la punta del morro (`FloorY` = 0, `HorizonZ` = -4).
- Versión leída de `application/config/version` (0.1.0) y mostrada como `v0.1.0`.
- Los halos del texto son sombras sin desplazamiento (`LabelSettings.Shadow*`): más suaves que el brillo del lienzo de diseño.
- Godot puede reescribir `run/main_scene` de `project.godot` como `uid://` al abrir el editor: es normal.

## Pausa y resultados

(spec `docs/pausa-y-resultados.md` v1.1, rama `feature/pause`): hecho, con tests de `PauseLogic` y validado por el usuario.

- ESC (acción `pause`) abre la pausa en la previa, en carrera y con los resultados. Congela nave, cronómetro, semáforo, recarga del boost y el retardo de los resultados. Opciones CONTINUE / RESTART / BACK TO MAIN MENU; RESTART y BACK piden confirmación (NO / YES, NO por defecto) salvo con la carrera terminada. ESC en la pausa = CONTINUE; en la confirmación = NO (vuelve con la opción de origen seleccionada).
- Al continuar, `Player.BlockInputUntilReleased()`: la nave ignora conducción, derrape y boost hasta que se sueltan todas sus teclas (lo pulsado en la pausa no llega a la nave).
- Aspecto: `MenuBand` de 260 px con PAUSED / `ESC · CONTINUE` a la izquierda, separador y opciones como el menú principal. El título de confirmación se reduce solo si no cabe antes del separador (`ConfirmTitleFontSize` es el máximo). Parámetros en el nodo `PauseMenu` de `Main.tscn`.
- Resultados: `MenuBand` de 340 px (`ResultsBandHeight` en Main) con tres columnas: RACE FINISHED + posición; BEST LAP + sectores (columnas alineadas); RESTART RACE / BACK TO MAIN MENU (RESTART seleccionada al aparecer). Las opciones se reducen solas si no caben antes del borde derecho (`ResultsOptionFontSize` = 24 es el máximo; con Orbitron quedan en 23). Si los sectores no caben, la franja crece centrada.
- Teclado de resultados en `Main` (con `menu_*`); el clic llega por `Hud.ResultsOptionChosen`. Con la pausa abierta, Main está congelado y la lista de resultados no responde. La acción `restart_race` ya no existe.
- Los valores de conducción de VECTOR viven en `Ship/VectorTuning` (`MaxSpeed = 110` m/s, `Drag = 5`, `TurnRate = 1.3`, `SteerResponse = 8`, ajustados por el usuario). Ya no están en el Inspector ni en `Main.tscn`: para tocar uno se cambia ahí, y Blade y Hammer lo arrastran por sus multiplicadores. Para afinar por nave está el panel de ajuste, no el Inspector.
- Decisiones del usuario que se salen del documento maestro y se mantienen: circuito cerrado, dos cámaras, vueltas y cronómetro dentro de la demo, boost por cargas que se recargan solo por tiempo (sin recarga por conducción limpia ni derrapes), 8 participantes por carrera, sin ventaja por buena reacción en la salida, derrape con tecla dedicada (Espacio) y boost en Shift.

## TIME TRIAL y récords

(spec `docs/time-trial.md` v1.3, rama `feature/timetrial`): hecho, con tests de la lógica pura y validado por el usuario.

- TIME TRIAL activa en el menú. Salida lanzada: la nave aparece quieta y centrada a 150 m antes de la meta con `READY?` (5 s, sin control; ESC y C sí funcionan; la pausa congela la espera). En el `GO!` (1 s visible) `Player.Launch` la pone de golpe al 60 % de `MaxSpeed` y se toma el control; la recarga del boost empieza ahí. Sin parrilla ni semáforo (`RaceSession.ForTimeTrial` + `ReadySequence`). RESTART vuelve a `READY?`. Parámetros en el grupo **Time Trial** de `Main` (`ReadyDuration`, `ReadyGoDuration`, distancia y velocidad de salida…).
- Texto de salida (RACE y TIME TRIAL): Orbitron Black con halo, 56 px sobre 1280×720 (`StartTextFontSize` en el grupo **Salida** de `Main`). Números y `READY?` en cian, `GO!` en naranja; en RACE el GO también es `GO!`. Las luces del semáforo no cambian. El cronómetro arranca al cruzar la meta hacia delante (antes, `OUT LAP` a 0). Vueltas libres: `RaceTracker.UnlimitedLaps` (= -1; 0 sigue siendo inválido), nunca `Finished` ni resultados; se sale con la pausa (RESTART y BACK siempre con confirmación).
- HUD en TIME TRIAL: `TIME TRIAL` + nombre del circuito arriba a la izquierda; `OUT LAP` / `LAP N`; `BEST` = récord de TIME TRIAL del circuito. `TimeTrialView`: delta por sector (`SECTOR N` + delta verde/rojo, 2,5 s) contra los tiempos de paso del récord, y franja de fin de vuelta (`MenuBand` de 120 px arriba, sin atenuar ni pausar) con `LAP N` + tiempo y `NEW RECORD` (detalle `-0.482 · PREVIOUS …` o `FIRST RECORD`) o el delta de la vuelta + `BEST …`. Se congelan con la pausa. Parámetros en el grupo **Time Trial** de `Main` (se pasan al HUD).
- Récords en `user://records.json` (en Windows, `%APPDATA%\Godot\app_userdata\VECTORY\`), por `Id` de circuito y modo, independientes: TIME TRIAL = mejor vuelta + tiempos de paso (se guarda al batirla, en ese momento); RACE = mejor tiempo total y mejor vuelta (al terminar la carrera; abandonar no guarda). Con otro número de checkpoints se conserva el tiempo pero no hay delta hasta un récord nuevo. Archivo corrupto o de otra versión → aviso en consola, `records.json.bak` y se empieza sin récords.
- Resultados de RACE: `TOTAL TIME` encima de `BEST LAP` (`RaceResult.TotalTime`). `NEW RECORD` va en la línea de la etiqueta (`TOTAL TIME  NEW RECORD`), no a la derecha del tiempo: junto a la mejor vuelta no cabía y pisaba las opciones.
- Para probar sin tocar los récords del usuario: apartar `records.json` (y la carpeta `ghosts` y `settings.json`, si existen) antes y restaurarlos (o borrar los creados) después. **Hazlo siempre antes de una prueba automática que pueda completar una vuelta, una carrera o cambiar GHOST**: el usuario ya tiene récords reales.
- NEW RECORD en resultados va en la línea de la etiqueta aunque la spec (7.2) diga "a la derecha del tiempo": decisión validada por el usuario.

## Pantalla RECORDS

(spec `docs/records.md` v1.1, rama `feature/records`): hecho, con tests de la lógica pura y validado por el usuario.

- RECORDS activa en el menú. Se abre dentro de la escena del menú (sin cambiar de escena): `MainMenu` oculta su título y opciones (`_content`) y deja de procesar input mientras está abierta; la versión sigue visible. Al volver, RECORDS queda seleccionada.
- Franja de 340 px (`MenuBand`) sobre el fondo del menú atenuado al 50 %, separadores en x = 450 y 915: `RECORDS` + selector `‹ CIRCUIT 01 ›` + `1 / 1` (flechas desactivadas con un circuito); TIME TRIAL (BEST LAP) y RACE (TOTAL TIME, BEST LAP) con tiempo y fecha `29 OCT 2026`, o `--:--.---` / `NO RECORD`; BACK / RESET RECORDS (opciones reducidas solas si no caben).
- RESET RECORDS → `RESET` / `RECORDS?` en naranja + `ALL CIRCUITS AND MODES` / `CANNOT BE UNDONE`, NO / YES (NO por defecto). YES guarda un archivo vacío con su versión (no se borra a mano).
- Input: W/S y flechas arriba/abajo, Enter/Espacio, `menu_left` / `menu_right` (A/D y flechas) para el circuito, `menu_back` (Escape) = BACK o NO. Ratón: hover, clic y flechas. El Enter que abre la pantalla no elige nada en ella (se ignora ese frame).
- Los récords se leen al abrir; los de circuitos que ya no están en `CircuitCatalog` no se muestran pero siguen en el archivo (y RESET los borra).

## Nave fantasma en TIME TRIAL

(spec `docs/ghost.md` v1.0, rama `feature/ghost`): hecha, con tests de la lógica pura y validada por el usuario.

- El fantasma es la vuelta récord de TIME TRIAL del circuito (la del `BEST` y el delta), con la nave que la hizo (`ship_01`). Aparece en la meta al empezar cada vuelta y sigue el tiempo de vuelta actual (así la pausa no lo desincroniza); en la `OUT LAP` no se ve y, si su vuelta termina antes, desaparece hasta la siguiente. Sin colisión ni efectos; se desvanece de 20 m a 6 m de la nave. Parámetros: opacidad y distancias en el nodo `GhostShip` de `Main.tscn`; `GhostSampleRate` (20) en el grupo **Fantasma** de `Main`.
- Cada vuelta se graba siempre (también con GHOST en OFF), con `RaceSession.LapStarted` (se lanza en la salida y tras cada `LapCompleted`). Si es récord, la grabación se guarda en ese momento como fantasma, a la vez que el récord. `Main` procesa la física con `ProcessPhysicsPriority = 1` para muestrear la nave después de que se mueva.
- Archivos: `user://ghosts/<Id>.json` (uno por circuito, separado de `records.json`) y `user://settings.json` (`ghostEnabled`, ON por defecto). El fantasma solo se usa si coinciden Id, checkpoints, firma del trazado y el tiempo del récord (±1 ms) y tiene al menos 2 muestras; si no, no se borra, se sobrescribe con el siguiente récord. Los récords anteriores a esta etapa no tienen fantasma hasta batirlos.
- Pausa de TIME TRIAL: CONTINUE, `GHOST: ON / OFF`, SETTINGS (desde SETTINGS etapa 4), RESTART, BACK TO MAIN MENU (franja de 320 px y separador de 252 px). Elegir GHOST cambia el ajuste, lo guarda y la pausa sigue abierta; sin fantasma válido sale desactivada (sin `COMING SOON`), evaluada cada vez que se abre. La pausa de RACE no cambia.
- RESET RECORDS (pantalla RECORDS) borra también todos los fantasmas; el ajuste GHOST no se toca.

## Barreras y colisiones

(spec `docs/barreras-y-colisiones.md` v1.1, rama `feature/barrier-colision`): hechas, con tests de la lógica pura y validadas por el usuario. Sustituyen a los límites laterales (`TrackLimits` ya no existe).

- Barrera a cada lado, 0,5 m por fuera del borde, 3 m de alto: franja cian abajo (0–0,4 m) y arriba (2,4–3 m) con base y remate gruesos (dos líneas a 4 cm), línea media azul a 1,4 m, travesaños y verticales cada ~4 m (ajustadas a la vuelta). Malla de líneas aparte (`BarrierMesh`) con un shader: las líneas llevan en UV la distancia sobre el eje y el lado, y el destello se pinta con uniforms, sin rehacer la malla. Colores `Palette.Barrier*`. Parámetros en los grupos **Barrera** y **Destello de la barrera** del Track.
- Colisión sin físicas: contacto si |lateral| + semiancho ≥ desplazamiento de la barrera; la nave vuelve justo al límite. Semiancho **3,4 m** (puntas de las alas), aunque la spec dice 1,9: decisión del usuario. Niveles por velocidad perpendicular: roce (< 30 km/h: se desliza, −4 % y 30 % de enderezado solo al empezar el contacto, luego 20 km/h/s), medio (rebote 0,4, −20 %, dirección girada hacia dentro la mitad del ángulo) y fuerte (≥ 90 km/h: rebote 0,5, −45 % y 1 s de giro y aceleración del 50 % al 100 %). En medio y fuerte la pérdida se aplica a la velocidad a lo largo de la barrera; la perpendicular rebota con su restitución. 0,3 s de espera por lado entre impactos (dentro de la espera cuenta como roce). No cancela el boost. Parámetros en los grupos **Colisiones** y **Sacudida de cámara** del Player (velocidades en km/h).
- Destello naranja por lado (roce 3 m / 40 % mientras roza y 0,2 s de apagado, sigue a la nave; medio 7 m / 0,4 s; fuerte 10 m / 0,6 s). Un roce no tapa un destello más fuerte hasta que este baja de su intensidad. Sacudida solo en medio y fuerte, al 50 % en cabina; uno más fuerte sustituye al que haya.
- Recolocación: tras 3 s contra la barrera a menos de 10 km/h, o al momento si la nave pasa 2 m más allá de la barrera. Solo con control (`CanDrive` y no `Finished`). En el punto del eje más cercano, centrada, mirando hacia delante y parada; no toca vueltas, boost ni la grabación del fantasma. Parámetros en el grupo **Recolocación** de `Main`.
- `Main` (en `_PhysicsProcess`, después del Player) conecta destello, sacudida y recolocación con `Player.LastBarrierTouch`. El fantasma no colisiona.

## Daños

(spec `docs/danos.md` v1.1, rama `feature/damage-system`): hechos, con tests de la lógica pura y validados por el usuario.

- Solo en RACE (en TIME TRIAL ni puntos, ni indicador, ni parpadeo). Impacto medio +1, fuerte +3, roce 0; nivel 1/2/3 desde 3/6/9 puntos. Solo suman con la carrera en `Running` (no en la previa ni terminada); la recolocación no suma ni repara. No baja en la carrera; RESTART empieza en 0.
- Nivel 2: punta ×0,92. Nivel 3: punta ×0,85, giro ×0,85 y boost bloqueado (las cargas se siguen ganando; un impulso en curso termina normal). `Player` recibe `TopSpeedFactor`, `TurnRateFactor` y `BoostAllowed` (no conoce el daño) y los aplica al montar `ShipTuning`; el exceso sobre la nueva punta se pierde con la regla del boost.
- Parpadeo: ~10/20/35 % de las aristas de la nave y la cabina, cada 0,5–1 s en los tres niveles, 6–15 s al 10 % (valores ajustados por el usuario); se mantienen al subir de nivel; la pausa lo congela. El material de parpadeo solo se pone con daño (menú y fantasma no cambian). La "opacidad" se aplica **multiplicando el color**, no con `ALPHA`: con `ALPHA` el material pasa a transparentes y toda la nave pierde glow.
- HUD: tres segmentos (22×8 px y separación 4 sobre 1280×720, ×1,5) a 24 px a la izquierda de las esferas: borde verde (0), uno amarillo (1), dos rojos (2), tres rojos parpadeando a 2 Hz (3). Esferas con carga en rojo atenuado con nivel 3.
- Parámetros: grupo **Daños** de `Main` (puntos, niveles, factores y medidas del indicador) y **Daños (parpadeo)** del Player. `Main` conecta todo con `LastBarrierTouch` y `LevelChanged`; consola `[Race] Damage level N (P points)`.

## Conducción avanzada: derrape e inclinación

(spec `docs/conduccion-avanzada.md` v1.2, rama `feature/advanced-driving`): hecha, con tests de la lógica pura (`DriftTests`) y validada por el usuario (también el arreglo de la v1.2). Solo física e inclinación de la nave; la cámara va en otra spec.

- Se probaron dos modos de entrada y se quedó el de tecla dedicada: **Espacio** (acción `drift`) + A/D a 120 km/h o más entra en derrape; se sale al soltar Espacio o A/D o bajo 60 km/h. Espacio solo no hace nada y no frena; S frena siempre al 100 % (y corta el boost, como siempre). El boost pasó a **Shift**. El modo A (S + giro) se quitó.
- Modelo: el mismo de antes (la velocidad real se acerca a morro × velocidad del motor con `LateralGrip`) multiplicando el agarre por `GripFactor`: 0 % en derrape, 50 % contravolanteando (girar hacia el lado al que desliza), y al salir vuelve al 100 % de forma lineal en 3 s. En derrape: giro ×1,4 (se multiplica con daño y corrección de impacto), aceleración 50 %, pérdida 5 km/h/s + hasta 10 km/h/s según el ángulo, ángulo máximo 60°. El tope del ángulo solo se aplica en derrape y en la recuperación del agarre (así la conducción normal y los rebotes no cambian). Sin tiempo máximo ni ayudas.
- Como con poco agarre la velocidad real apenas sigue al motor, en derrape y en la recuperación del agarre el cambio de la velocidad del motor de cada paso (W, S, boost, pérdidas) se suma también a la velocidad real hacia el morro (`PushAlongNose`), y en derrape el motor no supera la velocidad real (lo perdido, también con el tope del ángulo, no se recupera solo al salir). Antes de este arreglo, con agarre 0, S y el boost no hacían nada hasta salir del derrape. Mantener el derrape girando hasta el tope de 60° frena mucho la nave.
- Un impacto medio o fuerte termina el derrape y no se vuelve a entrar hasta soltar Espacio o A/D; el roce no lo corta. Recolocación, `PlaceAt` y `Launch` lo dejan todo a cero (agarre 100 %). Sin control (previa, terminada) no se derrapa. El boost suma en la dirección del morro.
- Inclinación (`ShipBank`): objetivo = máximo × giro suavizado × (velocidad real / punta, con tope en 1); 25° normal, 20° en derrape; suavizado de 0,15 s. Solo la geometría exterior (`Spaceship`); la cabina no hereda esta inclinación (la suya, más sutil, es de la spec de cámara; `MaxBank` ya no existe). El fantasma graba la inclinación sin cambiar el formato.
- Parámetros en los grupos **Derrape** e **Inclinación** del Player (velocidades en km/h, ángulos en grados).

## Cámara: efectos de la conducción avanzada

(spec `docs/camara.md` v1.1, rama `feature/camera`): hechos, con tests de la lógica pura (`CameraEffectsTests`) y ajustados por el usuario en pista. Solo visuales: no cambian giro, física ni control.

- Inclinación de la cabina: solo en cabina, ladea juntos cámara y marco (se aplica a la cámara de `Cockpit`, que tiene el marco de hijo). Objetivo = inclinación objetivo de la nave (`ShipBank.Target`) × 0,4, tope 8°, suavizado de 0,35 s (más lento que el de la nave). Factor 0 = no se inclina. La cámara exterior no se inclina.
- Vibración: solo posición, sin rotar. Desde el 85 % de la punta actual (con daño, la reducida) hasta el máximo en la punta; ×1,5 con boost; 0,03 m en cabina y 0,018 m en exterior; 8 Hz base (suma de senos del tiempo, determinista); intensidad suavizada 0,2 s.
- Boost (`ShipBoost.IsImpulseActive`: subida + mantenimiento): +8° de FOV en las dos cámaras y empuje hacia atrás de 0,05 m en cabina y 0,6 m en exterior; entra en 0,25 s y sale en 0,5 s (curva smoothstep), también al cancelarlo frenando. El marco de la cabina se escala con el FOV, así en pantalla no cambia.
- Se calculan siempre para las dos cámaras (cambiar con C no da saltos). La pausa los congela (no corre el `_PhysicsProcess`); `Respawn` y `PlaceAt` los ponen a cero al momento. Se suman a la sacudida de impacto, que no cambia. Menú y fantasma no tienen efectos.
- Parámetros en el grupo **Efectos de cámara** del Player (ángulos en grados); `Player` los copia a un `CameraEffectSettings` cada paso. Sin menú SETTINGS ni guardado en disco todavía (la spec, sección 6, propone inclinación 0–100 %, vibración 0–100 % y efecto del boost ON/OFF).
- Main.tscn no guarda valores de cámara: todos son los valores por defecto del código.

## Selector de circuito

(spec `docs/selector-circuito.md` v1.0, rama `feature/circuit-selector`): hecho, con tests de la lógica pura y validado por el usuario.

- RACE y TIME TRIAL abren SELECT CIRCUIT en su modo, dentro de la escena del menú (como RECORDS): se ocultan título, opciones, nave, rejilla y sombra del menú; la versión sigue visible. SHIP SELECTION (antes START, seleccionada al abrir) abre SELECT SHIP; BACK / ESC vuelve al menú con la opción del modo seleccionada. Se recuerda el circuito visto (también al salir con BACK) en esta ejecución; no se guarda en disco. RESTART no pasa por los selectores.
- Izquierda: `RACE · SELECT CIRCUIT`, nombre en Orbitron Black 54 px (+ etiqueta naranja `TEST` en los de pruebas), descripción, botones `‹ ›` con `01 / 02`, y la miniatura (bordes cian, centro azul discontinuo, meta naranja, rejilla `MiniatureGrid`), escalada a ~700 px, 62° y una vuelta cada 50 s. Derecha (desde x = 836): TRACK DATA (8 datos calculados, `MAX BANKING` siempre `0°`), ELEVATION PROFILE (120 muestras, escala mínima ±20 m), RECORDS del modo (RACE: TOTAL TIME / BEST LAP; TIME TRIAL: BEST LAP / GHOST) y SHIP SELECTION / BACK. Pie `← → CIRCUIT · ↑ ↓ OPTION · ENTER SELECT`.
- Datos calculados al abrir (una vez por circuito) con el mismo eje que la carrera: `Track.DefaultTrackY`, `Track.DefaultGridSlots` y `RaceSession.RaceLaps` (constantes sacadas para no duplicar valores). En CIRCUIT 01 sale 4.2 KM, 6 curvas y una recta de 1310 M (la de meta es real).
- El perfil mide la altura respecto a la meta (la pista va a −2 m y así sale plana en el centro).
- Los checkpoints de TEST OVAL van a distancias iguales (1/4, 2/4 y 3/4 de la vuelta), no a la salida de cada curva como dice la spec: el formato de `TrackDefinition` no permite colocarlos y el usuario decidió no cambiarlo.
- Parámetros en el Inspector de `CircuitSelectScreen` (tamaños, perfil, miniatura) y de `CircuitMiniature`; `IncludeTestCircuits` en `CircuitCatalog`.

## Pista 3D: desniveles, peraltes y saltos

(spec `docs/pista-3d.md` v1.1, rama `feature/track-3d`): hecha, con tests de la lógica pura y validada por el usuario.

- `TrackDefinition` gana `ElevationKeys` y `BankKeys` (distancia sobre el eje en planta, altura en m / peralte en grados; positivo = borde derecho más alto). Sin claves la pista es plana: `circuit_01` y `test_oval` no cambian y conservan su firma, récords y fantasmas. Avisos en consola (sin colgar) con peralte > 35°, pendiente > 15° o claves desordenadas / fuera de la vuelta (se ignoran). Límites en el grupo **Pista 3D** del Track.
- Toda la geometría (bordes, líneas, transversales, barreras con verticales a lo largo de N, meta, checkpoints, arcos y parrilla) sale del marco de la pista. La colisión con la barrera mide el lateral sobre la superficie; la corrección se aplica en planta a lo largo de la parte horizontal de B. La rejilla de fondo baja a 2 m por debajo del punto más bajo de la pista.
- **Decisión técnica**: la dinámica sigue en planta (no se cambió cómo `Player` guarda posición, velocidad ni rumbo) y la nave flota 2 m en vertical sobre la superficie; con pendientes de 8° la diferencia es < 1 %. En llano todo da exactamente lo mismo que antes.
- Despegue: cuando v² × curvatura del perfil (solo la de la altura, no el movimiento lateral sobre el peralte) supera la gravedad. Gravedad **14 m/s²** (ajustada; la spec v1.0 decía 6): en TEST HILLS despega desde ~325 km/h. En el aire: sin W/S ni agarre, giro al 30 %, sin entrar en derrape (el estado se resuelve al aterrizar), boost sí, barrera igual; morro hacia el movimiento (tope 20°, 0,3 s) y ladeo a 0. Tocando una cresta que pide más del 70 % de la gravedad no aterriza (evita despegar y aterrizar en cada paso). Aterrizaje: fuera la velocidad contra la superficie, pérdida del **10 %** (ajustada; la spec decía 0), sacudida media (≥ 3 m/s) o fuerte (≥ 8 m/s), compresión de 0,3 m en 0,2 s (nave y cabina), alineación en 0,15 s; sin daño.
- Pendiente: punta y aceleración ×0,7 subiendo / ×1,3 bajando a 10° (proporcional, con tope), según hacia dónde apunta la nave respecto al eje; el exceso se pierde con la regla de siempre. Peralte a favor del giro: agarre ×1,4 y giro ×1,15 a 25° (en contra, ×0,6 y ×0,85; tope a 35°; sin girar o en el aire, ×1).
- Cámaras: la cabina va con la nave (peralte completo; `CockpitTrackBankFactor` en **Efectos de cámara** para reducirlo); la exterior sigue el "arriba" de la superficie con 0,3 s (`CameraUpSmoothing`), y el del mundo en el aire. Recolocación y colocación dejan la nave en el suelo y alineada. `MAX BANKING` del selector muestra el peralte real.
- Parámetros en los grupos **Vuelo** y **Pendiente y peralte** del Player.

## Elementos del circuito

(spec `docs/elementos-circuito.md` v1.0, rama `feature/circuit-elements-design`): hechos, con tests de la lógica pura y validados por el usuario. Nada se pinta en la pista salvo las marcas de parrilla.

- Suelo (diseño 0): bordes cian, dos carriles azules discontinuos a ±1/3 del medio ancho (5 m cada 10 m) y línea central al 85 %, transversales cada 10 m al 65 %. Solo visual: firmas, récords y fantasmas no cambian.
- Meta: pórtico doble naranja de medio hexágono (12 m, 4 m entre arcos, pilares 2 m por fuera del borde) con uniones y X; destella (×3,5, 70 % blanco, 0,6 s, caída cuadrática) en cada cruce hacia delante, también el primero tras la salida.
- Checkpoints: pórtico doble rectangular cian al 50 % (9 m, 3 m entre arcos); destello suave (×1,6, 0,45 s). Panel en el arco de entrada con `S1   0:23.456` y la diferencia con el mejor sector anterior de la nave (cian mejora, naranja empeora), 2 s; mira a las naves que llegan, así que el jugador lo ve con la cámara exterior. El HUD muestra lo mismo 2 s bajo `BEST` (también el sector de la meta).
- Semáforo en el arco de entrada de la meta (centro a 9,9 m): 5 octógonos naranjas, encendidos con 4 anillos interiores, destello cian en el GO (0,7 s). Se quitó el semáforo 2D del HUD; la cuenta atrás y el GO! siguen. En TIME TRIAL se ve apagado.
- Parrilla (solo RACE): marco de luz de 3,6 × 6,4 m por puesto, centrado en la nave, con su número 1 m detrás (como en la maqueta, aunque la spec diga "delante"); el del jugador en blanco. Se apagan en 0,5 s desde el GO y no vuelven.
- Túneles (`Tunnels`): sección octogonal abierta por abajo, anillos azules cada 8 m, largueros cian, celosía alterna y bocas dobles; dos pulsos a 120 m/s por shader. Solo geometría: sin colisión.
- Chevrons (`CurveWarnings`): `>>` naranjas cada 9 m sobre la barrera exterior (lado calculado por el giro del eje), de frente a la nave y apuntando al giro, como en la maqueta; ola a 2,2 Hz con un ciclo cada 45 m.
- Cresta (`CrestWarnings`): balizas en las dos barreras a 150 / 100 / 50 m con 1 / 2 / 3 flechas (latido 0,6 Hz) y barrera naranja de −45 a +45 m (sustituye a la cian, con un segundo remate 0,35 m más arriba; latido 0,8 Hz).
- Los fantasmas no hacen destellar nada. Parámetros en los grupos **Suelo**, **Meta**, **Checkpoints**, **Parrilla**, **Semáforo**, **Túneles**, **Avisos de curva** y **Cresta** del Track.

## Selector de naves

(spec `docs/selector-naves.md` v1.1, rama `feature/ship-selector`): hecho, con tests de la lógica pura y validado por el usuario.

- SELECT SHIP va entre SELECT CIRCUIT y la carrera, dentro de la escena del menú. Naves en orden BLADE, VECTOR y HAMMER; solo VECTOR es elegible y las otras dos salen como COMING SOON (placeholder, datos en `—`, START desactivada y BACK seleccionada). Se recuerda la nave elegida en esta ejecución, no en disco. BACK / ESC vuelve a SELECT CIRCUIT con el mismo circuito y SHIP SELECTION seleccionada. La carrera, el fantasma y los récords no cambian según la nave.
- Holograma: instancia de `Spaceship` con material propio que multiplica el color según la profundidad (aristas lejanas al 35 %, sin `ALPHA`), en el mundo del menú con cámara propia que no gira, así los giros van respecto a la pantalla. Una vuelta cada 20 s; arrastre libre en esfera con 0,01 rad por píxel de 1280×720, inercia de 0,4 s (sin inercia si el ratón llevaba quieto más de 80 ms) y giro automático de vuelta a los 3 s con rampa de 1 s. Mientras se ve una COMING SOON se congela, para que VECTOR vuelva en la misma orientación.
- Rejilla y anillos están en 3D sobre un suelo calculado desde las medidas en píxeles de la spec: el anillo es un círculo real (centro en y ≈ 550; la spec no daba esa altura) y el horizonte queda en y ≈ 500.
- SHIP DATA se calcula con `VectorTuning`: `396 KM/H`, `0–200 · 2.2 S`, `74 °/S`, GRIP solo barra, `200–0 · 1.2 S`. Barras: 5 + redondeo(50 × (valor / Vector − 1)), entre 0 y 10. El jugador no ve en ningún sitio que Vector es la referencia. SHARED SYSTEMS: `3 × +100 KM/H` y `3 LEVELS` (`OFF` en TIME TRIAL).
- La opción de SELECT CIRCUIT se llama SHIP SELECTION aunque su lienzo diga START: manda la spec. Cabe a sus 22 px (`FitFontSize` la reduciría si no).
- Parámetros en el Inspector de `ShipSelectScreen` (grupos **Aspecto** y **Holograma**) y de `ShipHologram`.

## Definición de nave

(spec `docs/naves-1-definicion.md` v1.2, rama `refactor/ship-definition`, versión 0.13.1): hecha, con tests de la lógica pura y validada por el usuario. Refactor sin cambios para el jugador.

- Cada nave tiene `ShipDefinition`: perfil técnico (`ShipTuning`) y perfil visual (casco, cabina, encuadre de las cámaras, semiancho de colisión, morro y caja física).
- Semiancho de VECTOR: **3,4 m** (el ancho de colisión es el ancho de la nave: la punta del ala si tiene alas). Se define como valor en el perfil, no se calcula del casco. La caja física de 6,8 × 1,2 × 7,2 hoy no choca con nada; se conserva.
- Siguen comunes y en el Inspector: boost, Derrape, Vuelo, Pendiente y peralte, Inclinación, el resto de Colisiones, `CameraFollow`, `BaseFov`, `MaxFov`, `CameraUpSmoothing`. El FOV 80 de cabina va en el perfil porque el marco está dibujado para él. La spec 2 los ha dejado comunes a todas las naves.
- El fantasma usa el casco de la nave de su archivo (`ShipDesignId`). El encuadre de `MenuBackground` se queda en esa pantalla (siempre muestra `Default`). El del holograma se calcula una vez en `_Ready`: la spec 4 tendrá que recalcularlo con naves de otro tamaño.
- Toberas y estela no entran: las añadirá `efectos-velocidad` al perfil visual. `docs/efectos-velocidad.md` y `docs/escenografia.md` están guardadas sin implementar y **no se tocan hasta que el usuario lo diga**.
- Commits de refactor sin cambios para el jugador: prefijo `refactor:`.

## Perfil técnico, colisión y ajuste en pruebas

(spec `docs/naves-2-tecnico.md` v1.1, rama `feature/ship-tuning`, versión 0.13.2): hecho, con tests de la lógica pura y validado por el usuario. Para el jugador no cambia nada.

- `ship_02` (Blade) y `ship_03` (Hammer) tienen definición: multiplicadores sobre Vector, tope ±10 % comprobado en un test. Blade: punta ×1,08, aceleración ×0,94, agarre ×0,92, frenada ×1,02. Hammer: punta ×0,94, aceleración ×1,10, giro ×0,96, agarre ×1,04, frenada ×0,96. Son los valores de arranque de la spec, sin cambios tras la prueba.
- Semiancho de colisión: Vector 3,4 m (ya lo era), Hammer 2,5 m y Blade 1,6 m. **Vector es la más ancha y no tiene compensación**: si la ventaja de ancho pesa demasiado, se compensa en los multiplicadores, no en el ancho. Con la pista de 40 m quedan 17,1 / 18,0 / 18,9 m libres por lado.
- Siguen no elegibles: el selector las muestra como COMING SOON con datos `—` aunque tengan definición. Solo se conducen con el panel.
- Panel de ajuste (solo con `OS.IsDebugBuild()`, en carrera): F9 panel, F10 cambia de nave, F11 vuelca los multiplicadores en la consola (panel Salida del editor y `godot.log`), F12 vuelve a los valores de la definición. Acciones `debug_tuning_*`. Deslizadores de ±20 %, con ratón y sin foco; lo que pasa del tope sale en naranja. Funciona también con la pausa, por encima de ella. La nave y los valores duran hasta cerrar el juego (también con RESTART y al volver al menú, sin que se entere el selector) y no se guardan en disco.
- Una vez usado F10 o un deslizador, no se guarda ningún récord ni fantasma hasta cerrar el juego, aunque se pulse F12: sin `NEW RECORD`, con aviso en consola si se habría guardado. `BEST`, delta y fantasma existentes siguen visibles.

## Cascos de Blade y Hammer

(spec `docs/naves-3-cascos.md` v1.1, rama `feature/ship-geometry`, versión 0.13.3): hechos, con tests de la lógica pura y validados por el usuario. Para el jugador no cambia nada: solo se ven con el panel de ajuste.

- Blade = `Interceptor_E` y Hammer = `Vanguard_C` de `designs/naves-geometria.js`, con los mismos puntos, orden y colores. Largo / semiancho / alto / segmentos: Blade 8,8 / 1,6 / 0,62 / 138; Hammer 6,6 / 2,5 / 1,40 / 126; Vector 7,2 / 3,4 / 1,0 / 118. Las toberas son parte del casco.
- Cámara exterior: el encuadre de Vector × 1,22 (Blade) y × 0,92 (Hammer), también el punto al que mira, para que el ángulo no cambie. Son los valores de arranque, sin cambios tras la prueba.
- F10 cambia también el casco y el encuadre exterior, también con la pausa y tras RESTART. Con daño, el parpadeo del casco se rehace con el mismo nivel y vuelve a sortear las aristas. Caja física y posición no cambian (cabina y ojo, ver **Cabinas**).
- Morro y caja física de Blade y Hammer están en su perfil, pero no tienen efecto hasta la spec 4.
- La llama y la estela no entran: los datos de cada nave están en la sección "Datos de cada nave" de `docs/efectos-velocidad.md`, que sigue sin implementarse.

## Cabinas: etapa 1, base y Vector

(spec `docs/naves-3b-cabinas.md` v1.1, rama `feature/ship-cockpits`; la versión sube a 0.13.4 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado. Sustituye a lo que las secciones anteriores dicen del marco de líneas 3D de la cabina, que ya no existe.

- La cabina es una capa 2D (`CanvasLayer` en la capa 0, debajo del HUD) a ×1,5 sobre 1920×1080. Va fija en pantalla: lo que se ladea, vibra o se abre con el boost es el mundo. Fuera de 16:9 Godot pone bandas negras (`canvas_items` + `keep`), también sobre el 3D, así que la capa no calcula franjas. Sin bloom: el glow solo afecta al 3D; el halo del HUD se aproxima con una copia mayor y tenue.
- Los elementos van en el orden del diseño y se dibujan por tramos seguidos: los fijos solo se redibujan cuando parpadea una arista y los vivos, cada frame. Parpadean los trazos de la parte fija, con los valores de siempre del Inspector (ver **Rendimiento de las cabinas**).
- En cabina, velocidad, boost y daño salen en el cuadro de mando y se ocultan del HUD de pantalla; posición, vuelta y tiempos no cambian, aunque quedan cruzados por los pilares. En TIME TRIAL (`Player.CockpitDamageEnabled` en false) el daño queda apagado.
- **Decisión del usuario**: cámara de cabina inclinada −8° (`CockpitFraming.PitchDegrees`), para dejar el punto de fuga en y ≈ 300 de 720 como en el diseño; la altura del ojo no lo mueve. Con el boost sube a unos 307 por el FOV.
- Luz: tinte naranja, tinte rojo y brillo de las pantallas, con intensidades en el grupo **Cabina** del Player.
- Se respeta una rareza del diseño: algunos tornillos llevan la ranura por la mitad porque el archivo concatena `x + 2` sobre un texto (`CockpitKit.ScrewRoundedX`).

## Cabinas: etapa 2, Blade

(spec `docs/naves-3b-cabinas.md` v1.1, rama `feature/ship-cockpits`): hecha, con tests de la lógica pura y validada por el usuario. Solo se ve con F10: Blade sigue sin ser elegible.

- BURBUJA: arco fino, morro largo y pantalla larga con todo el HUD. La barra de velocidad se rellena en el juego aunque en el lienzo no, por un fallo del archivo; la marca naranja va en la punta de la nave (428 km/h en Blade).
- Ojo: el de Vector con la altura × 0,62 (0,279 m), misma profundidad, FOV 80 e inclinación −8°. Es el valor de arranque, sin cambios tras la prueba.
- F10 cambia también cabina y ojo (corrige la spec 3), con la pausa y tras RESTART. Con daño, el parpadeo de casco y cabina se rehace con el mismo nivel y vuelve a sortear las aristas.
- El fantasma dibuja la nave de su archivo, no la del jugador: con F10 se sigue viendo el de Vector hasta que la spec 4 permita grabar con otra nave.

## Cabinas: etapa 3, Hammer

(spec `docs/naves-3b-cabinas.md` v1.1, rama `feature/ship-cockpits`, versión 0.13.4): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec 3b. Solo se ve con F10.

- BÚNKER: canard delante, cristal dividido por pilares de una pieza, dial central, boost con tres luces bajo tapas de seguridad y daño en tres placas atornilladas. El desgaste de los pilares usa el generador del diseño con las semillas 11, 23, 37 y 51.
- Dial (centro (640, 672), radio 48, de 150° a 390°): arco de fondo, tramo final desde la punta, arco de velocidad, 11 marcas, números y aguja. Números y tramo final siguen la escala de cada nave (472 km/h en Hammer). El tramo final es naranja, como en el archivo, aunque la spec diga rojo. Que el dial sobresalga de la pantalla es del diseño y el usuario lo da por bueno.
- Ojo: el de Vector con la altura × 1,40 (0,63 m), misma profundidad, FOV 80 e inclinación −8°. Es el valor de arranque, sin cambios tras la prueba.

## Rendimiento de las cabinas

(pedido por el usuario tras probar la etapa 3): redibujar es lo que cuesta, no enseñar lo ya dibujado; un redibujado completo del Búnker tardaba ~30 ms y daba tirones en cabina con daño. **Que no vuelva a pasar es muy importante para el usuario.** Medido conduciendo a 144 Hz, Hammer con daño 3 pasó de 108 FPS y 148 frames de más de 16,7 ms a 144 FPS y ninguno. No se ha probado en un PC flojo.

- La parte fija va en tramos de hasta 30 elementos y solo se redibuja el tramo donde cambió una arista; la parte viva, solo si cambia algo (`SameDrawing`).
- Tornillos, remaches, arañazos, lamas de las rejillas de Hammer y marcas finas del dial no parpadean (`AddDetail`): 131 aristas en Vector, 97 en Blade y 89 en Hammer. Decisión del usuario.
- En la cámara exterior la capa no se oculta: se aparta de la pantalla con `Offset`, porque al volver a enseñar algo oculto Godot lo redibuja entero. Lo que parpadea mientras tanto se redibuja al volver.
- Lo menudo que no cambia (círculos de hasta 4 px de radio y ranuras cortas) se dibuja de antemano en una textura común por cabina (`CockpitSpriteAtlas`), porque Godot agrupa en una llamada los rectángulos seguidos de una misma textura: unas 550 / 420 / 880 llamadas de dibujo por frame en Vector / Blade / Hammer.
- Una barra de menos de 0,25 px no se dibuja: tan fina no se puede triangular y salía un error en cada frame al parar.
- Para medir: sin vsync (`Engine.max_fps = 0`) el coste se ve mejor, pero los tirones se cuentan con vsync; mirar el peor frame y los frames lentos, no los FPS medios.

## Nombres definitivos: BLADE y HAMMER

(spec `docs/naves-4-integracion.md` v1.1, etapa 0, rama `feature/ship-integration`): hecho, con tests y validado por el usuario. Refactor: conducción y aspecto iguales; cambian los textos y el rótulo de la cabina de Blade, `BLADE · BLD-02`. Las naves siguen sin poder elegirse.

- `ship_01` = VECTOR, `ship_02` = BLADE (antes Interceptor / Hoja), `ship_03` = HAMMER (antes Vanguard / Martillo). Los ids no cambian: los fantasmas y los récords los usan.
- **Los nombres viejos se conservan a propósito** en `designs/` (en el lienzo siguen siendo Hoja y Martillo, y el archivo guarda las opciones descartadas), en las citas a `designs/` de los comentarios (`Interceptor_E`, `Cab_Hoja_1`…), en las specs ya hechas y en el documento maestro. `docs/efectos-velocidad.md` no se toca hasta implementarla.

## Selector con las tres naves

(spec `docs/naves-4-integracion.md` v1.1, etapa 1, rama `feature/ship-integration`): hecho, con tests de la lógica pura y validado por el usuario. Sustituye a lo que las secciones anteriores dicen de que BLADE y HAMMER no son elegibles y de que el encuadre del holograma se calcula una vez.

- BLADE, VECTOR y HAMMER se eligen en SELECT SHIP con holograma, datos y START. El COMING SOON sigue en el código para naves futuras.
- Holograma: la escala es común (Vector a 480 px de ancho; `ShipScreenWidth` en el Inspector de `ShipSelectScreen`) y la cámara no se mueve. Cada nave se centra por el centro de su caja. Esferas de 9,95 / 9,38 / 8,40 m (Vector / Blade / Hammer); una prueba avisa si una nave pasa de la de Vector, y entonces habría que calcular la escala con la más grande.
- Última nave: START la guarda en `lastShipDesignId` de `settings.json` (sin subir la versión de formato: el campo es opcional). `MainMenu` la lee solo la primera vez que se abre; `Main.tscn` ejecutada sola corre con VECTOR. Se guarda el id tal cual y `ShipCatalog.StartShip` decide al arrancar. RESET RECORDS no lo borra. La nave del fondo del menú sigue siendo VECTOR.

## Carrera, TIME TRIAL, fantasma y resultados con cada nave

(spec `docs/naves-4-integracion.md` v1.1, etapa 2, rama `feature/ship-integration`): hecho, con tests de la lógica pura y validado por el usuario. Sustituye a lo que las secciones anteriores dicen de que el panel se queda con su nave al volver al menú y de que el fantasma siempre es de Vector.

- Entrar con la nave elegida no necesitaba arreglos: nada dependía de pasar por F10. Medido entrando desde el selector, cada nave sale con su casco, su cabina, su ojo, su punta y su cámara exterior.
- Fantasma: el casco es siempre el de la nave de su archivo y se actualiza al momento al batir el récord. Antes solo se ponía al cargar uno guardado, así que un primer récord con otra nave salía con casco de Vector.
- Panel F9–F12: al entrar con una nave distinta de la elegida la última vez pasa a ella, con lo retocado, y F10 sigue desde ella. RESTART no la cambia. **Caso conocido**, solo de depuración: tras F10, elegir otra vez la misma nave que la última vez no devuelve el panel a ella, porque la sección 7 de la spec solo lo pide con otra nave distinta (la 4.1 parece decir lo contrario).
- Resultados de RACE: nombre de la nave bajo la posición, en Share Tech Mono de 16 px (`ResultsShipNameFontSize`, grupo **Resultados** de `Main`). Es la nave de la sesión (`Player.Definition`, que F10 no cambia).
- Para llegar a los resultados en una prueba automática, a 144 Hz los frames no sirven de medida: hay que esperar por tiempo los 1,5 s de `ResultsDelay`.

## Récords con nave

(spec `docs/naves-4-integracion.md` v1.1, etapa 3, rama `feature/ship-integration`, versión 0.14.0): hecho, con tests de la lógica pura y validado por el usuario. Cierra la spec 4: las tres naves son jugables de verdad.

- Cada récord de `records.json` (TIME TRIAL; RACE tiempo total y mejor vuelta) gana el campo opcional `shipDesignId`, sin subir la versión de formato. Sigue habiendo uno por circuito y modo: batirlo con otra nave lo sustituye. Tiempo total y mejor vuelta guardan cada uno su nave, así que pueden ser de naves distintas.
- Un récord sin el campo cuenta como VECTOR, también los hechos con BLADE o HAMMER antes de esta etapa. Un id que no está en el catálogo se carga igual y no enseña nave.
- RECORDS: `29 OCT 2026 · BLADE` detrás del tiempo; SELECT CIRCUIT sigue sin nave. **Fecha y nave van a 11 px** en vez de 14, validado por el usuario: es el mayor tamaño con el que el texto más largo deja 12 px hasta el separador de x = 915. Se calcula una vez con el texto y el tiempo más anchos posibles y vale para las tres filas, también para `NO RECORD`, así no salta al cambiar de circuito. Se avisa en la consola por debajo de 10 px.

## Curva de aceleración: etapa 1, curva común

(spec `docs/naves-5-curva-aceleracion.md` v1.0, rama `feature/ship-acceleration-curve`; la versión sube a 0.14.1 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Cambia la sensación de las tres naves. Sustituye a lo que las secciones anteriores dicen de que el panel de ajuste bloquea los récords.

- Con W por debajo de la punta, aceleración × max(empuje mínimo, 1 − (velocidad / punta)^exponente), con la velocidad del motor y la punta y la aceleración efectivas de ese momento (nave, daño, pendiente, derrape). Exponente 2 y empuje mínimo 10 %, iguales en las tres naves. Frenada, `Drag`, exceso sobre la punta, boost y pérdidas del derrape no cambian.
- `ShipTuning` lleva `AccelCurve` y `MinThrust`. Un `ShipTuning` sin curva (`AccelCurve` = 0, `AccelerationCurve.Linear`) acelera como antes: las pruebas de dinámica que montan el suyo no cambian.
- **Decisión**: el empuje mínimo es una constante, sin Inspector, aunque la spec lo pedía: el selector de naves también lo necesitará y no tiene acceso al `Player`.
- Medido en el juego con VECTOR, con el velocímetro: 0–200 en 2,63 s, 0–300 en 4,53 s y 396 km/h en 10,8 s (lineal: 2,40 / 3,51 / 5,4). Salen unos 0,2 s por encima del cálculo, y hasta 1 s en la punta, porque el velocímetro muestra la velocidad real, que va por detrás de la del motor por la inercia lateral (ya pasaba antes). Desde parado necesita unos 800 m para llegar a la punta.
- Derrape largo a fondo: como la aceleración cae arriba, VECTOR se estabiliza entre ~323 km/h (ángulo máximo) y ~373 km/h (poco ángulo), por cálculo. El usuario da el derrape por bueno.
- Panel (F9): casilla `LINEAR ACCEL (OLD)`, común a las tres naves; F12 no la quita.
- **Decisión del usuario, cambia la spec 2**: el panel ya no bloquea récords ni fantasma, porque guardarlos sirve para comparar naves; se guardan con la nave que se conduce, también con F10 (`TuningLab.DrivenShipId`). Sigue habiendo uno por circuito y modo: batirlo con otra nave lo sustituye, y el usuario no quiere uno por nave. El nombre de la nave en los resultados de RACE sigue siendo el de la sesión.

## Curva de aceleración: etapa 2, curva por nave y selector

(spec `docs/naves-5-curva-aceleracion.md` v1.0, rama `feature/ship-acceleration-curve`, versión 0.14.1): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec 5. Sustituye a lo que las secciones anteriores dicen del `0–200` lineal del selector.

- El exponente es un dato de cada nave (`VectorTuning.AccelCurve` y una constante en `BladeShip` y `HammerShip`): 2 en las tres, como valor de arranque. No es un multiplicador: su rango es 1,5–3,0 (`AccelerationCurve.IsWithinRange`), comprobado en un test. El empuje mínimo sigue siendo común.
- SHIP DATA: `ShipStats.SecondsTo` integra la dinámica real a 240 pasos por segundo, interpolando el cruce (sin eso, los 2,447 s de VECTOR salían `2.5`). La barra de `ACCELERATION` compara por tiempo: 5 + redondeo(50 × (tiempo de Vector / tiempo de la nave − 1)). VECTOR `2.4 S` · 5, BLADE `2.6 S` · 3, HAMMER `2.3 S` · 9. Como sale de integrar, la punta también mueve esta barra.
- Panel: `ACCEL CURVE` por nave (1,0–4,0, paso 0,1, naranja fuera de rango, con 0–200 y 0–300 al lado; también en VECTOR, cuyos porcentajes siguen bloqueados) y `MIN THRUST` común (0–30 %; `EMPUJE MIN` en la primera versión de la spec). Compara con VECTOR tal como esté en el panel. F11 vuelca también curvas y empuje mínimo; F12 devuelve la curva de esa nave y el empuje mínimo, sin quitar la casilla lineal.

## Equilibrio con piloto automático: etapa 0 y refactor previo

(spec `docs/naves-6-equilibrio.md` v1.0, rama `feature/ship-balance`): hechos, con tests de la lógica pura y validados por el usuario. Refactor sin cambios para el jugador: una nave ya se puede simular sin escena.

- La física de un paso pasó de `Player` a `ShipPhysics`, la colocación de `Track` a `TrackPlacement` y el bucle de cruces de `RaceSession` a `RaceTracker.Advance`. Daño y recolocación siguen en `Main`, porque ya son piezas puras con muy poca conexión: el simulador las usará directamente.
- `MoveAndSlide` se queda en `Player`: en la escena no hay nada contra lo que chocar, así que equivale a posición + velocidad × paso, que es lo que hace `ShipPhysics.Move`. `Track.ProjectOnAxis` y `AxisPoint` ya no existen.
- Valores por defecto en un solo sitio: `ShipPhysicsDefaults` y constantes en `DamageSettings`, `RespawnSettings`, `GridSettings` y `BarrierGeometry`. `Main.tscn` no sobrescribe ningún valor del `Player`.
- Comprobado con una sonda temporal, 6.000 pasos en cuatro escenarios (TIME TRIAL y RACE, `circuit_01` y `test_hills`, las tres naves): idéntico al bit antes y después.
- Inventario: física a 60 Hz; entrada todo o nada (`ShipInput`), con el giro suavizado dentro de la dinámica; `circuit_01` tiene 4 sectores.

## Equilibrio con piloto automático: etapa 1, simulador y piloto

(spec `docs/naves-6-equilibrio.md` v1.0, rama `feature/ship-balance`): hecha, con tests de la lógica pura y validada por el usuario. Para el jugador no cambia nada: solo depuración.

- Sin boost, en `circuit_01`: BLADE 38,750 (−1,800), VECTOR 40,550, HAMMER 42,383 (+1,833), sin contactos; BLADE gana los cuatro sectores. Reglas 1 y 2 en ✗: es lo que corrigen las etapas 2 y 3. **Riesgo abierto**: VECTOR no gana ningún sector y sus porcentajes no se tocan; es intermedia en cuatro de los cinco parámetros, empata en giro con BLADE y es la más ancha. Si la regla 2 no se puede cumplir, decide el usuario.
- Medido en el juego real con el piloto, sin ventana: 38,750 / 40,533 / 42,383, y BLADE en `test_hills` 18,750 igual que el simulador. Diferencia máxima 0,017 s.
- **F7, no F8** (acción `debug_autopilot`): F8 parece ser el atajo con el que Godot detiene el juego lanzado desde el editor (sin confirmar). Con el piloto usado, esa carrera no guarda récord ni fantasma aunque se quite, aunque el panel ya no lo bloquee desde la spec 5. El piloto de F7 no usa boost.
- Se apartan de la spec o la concretan: el margen del 97 % va solo sobre la velocidad de curva, porque si no la nave no llegaría a su punta; a más de 160 m de una curva la línea va forzada por el centro, porque a la curvatura le da igual el lateral en una recta larga. El ±0,1 s con el simulador se compara en la vuelta lanzada, porque en RACE se sale de un puesto aleatorio.
- Trampas ya resueltas, por si se toca el piloto: mirar la velocidad y no el morro hace oscilar la dirección; pulsar y soltar sin acumular el error deja el giro a saltos y la nave ±2,5 m fuera de la línea; suavizar con vecinos a índice fijo (o hacia el punto medio) pega la línea al interior, cierra el radio y **penaliza a la nave estrecha**. La anticipación (8 m + 0,3 s × velocidad) tiene una zona plana alrededor.
- El piloto no comete errores y pulsa con una precisión que una persona no tiene: en `test_hills` hace 18,75 s con BLADE sin boost y el récord del usuario es 19,25 s.

## Equilibrio con piloto automático: etapa 2, barrido

(spec `docs/naves-6-equilibrio.md` v1.0, rama `feature/ship-balance`): hecho, con tests de la lógica pura. Lanzado en Godot sin ventana; el usuario no lo ha probado desde el Inspector y lo da por bueno, porque los barridos los lanza el agente. Tampoco se ha visto el naranja de lo que se sale de rango. Para el jugador no cambia nada: no toca las definiciones.

- `MATCH` busca siempre en el rango permitido (multiplicadores 0,90–1,10 y curva 1,5–3,0), sin usar `From` y `To`, y compara en el primer circuito que no sea de pruebas. `SWEEP` y `MATCH` solo escriben en la consola. Barrer los porcentajes de VECTOR se permite, con un aviso, para experimentar.
- **Datos para la etapa 3**, en `circuit_01` y moviendo un solo parámetro: la punta lo decide casi todo (cada 1 % ≈ 0,33 s). Es el único parámetro con el que se iguala a VECTOR: BLADE ×1,006 (ahora ×1,08) y HAMMER ×0,997 (ahora ×0,94), lo que dejaría las tres casi con la misma punta. La frenada apenas cuenta. Con BLADE en ×1,006 los sectores quedan BLADE 2, VECTOR 2 y HAMMER 0: VECTOR sí puede ganar sectores. Ningún valor de un solo parámetro cumple las reglas 1 y 2: hay que mover varios, uno cada vez.

## Equilibrio con piloto automático: etapa 3, valores definitivos

(spec `docs/naves-6-equilibrio.md` v1.0, rama `feature/ship-balance`, versión 0.14.2): hecha y validada por el usuario conduciendo. Cierra la spec 6. Cambia cómo van BLADE y HAMMER. Sustituye a lo que las secciones anteriores dicen de sus multiplicadores, de su curva y de los datos que salen de ellos: 428 km/h en BLADE (ahora 412), 472 en la escala de HAMMER (ahora 488, su punta más el boost) y las barras de SHIP DATA.

- BLADE: punta ×1,04, aceleración ×0,94, giro ×0,90, agarre ×0,90, frenada ×1,02, curva 2,0. HAMMER: punta ×0,98, aceleración ×1,10, giro ×1,04, agarre ×1,10, frenada ×0,96, curva 1,5. VECTOR no cambia.
- En `circuit_01`, sin boost: BLADE 40,333 (−0,217), VECTOR 40,550, HAMMER 40,783 (+0,233), sin contactos. Sectores: BLADE S1 y S2 (las rectas), HAMMER S3 (el técnico), VECTOR S4. Con el piloto en el juego real: 40,333 / 40,533 / 40,767. Reglas 1 y 2 en ✓. Fuera de lo obligatorio, en `test_oval` HAMMER gana los cuatro sectores (−0,233) y en `test_hills` BLADE (−0,700).
- Elegidos con una búsqueda temporal de combinaciones (648 tandas, 901 parejas válidas): entre las de más diferencia de punta, sin depender de un empate en S4. El barrido de varios parámetros sigue fuera de `BalanceRunner`.
- **Lo que hay que saber antes de tocarlos**: VECTOR gana S4 por solo 0,033 s, así que un cambio pequeño en cualquier nave se lo puede quitar; lo vigila el test `The_definitions_pass_the_mandatory_rules_in_circuit_01`. La curva 1,5 de HAMMER está en el límite y le quita aceleración arriba (`0–200` en `2.4 S`, igual que VECTOR): sin ella ganaría también S4 y VECTOR se quedaría sin sectores. La punta se ha acercado (de 372–428 a 388–412 km/h), porque cada 1 % vale 0,33 s.
- Selector: `412 KM/H`, `2.6 S`, `67 °/S` en BLADE, con `HANDLING` y `GRIP` a 0 segmentos; `388 KM/H`, `2.4 S`, `77 °/S` en HAMMER, con `GRIP` a 10. VECTOR sigue igual.
- Los récords y fantasmas hechos con BLADE o HAMMER antes de esta versión se conservan aunque esas naves ya no vayan igual.

## Radar: etapa 1, naves de prueba y radar

(spec `docs/radar-minimapa.md` v1.0, rama `feature/radar-minimap`; la versión sube en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Para el jugador solo aparece el radar, vacío hasta que haya rivales. Se apartan de la spec, por decisión del usuario:

- **F6, no F7**, para las naves de prueba (acción `debug_test_ships`): F7 es el piloto. `docs/cabinas-3d-1-vector.md` también dice F7 en su prueba 18b.
- **El radar va fijo en pantalla también en cabina**: la spec habla de inclinarlo "como el resto del HUD de cabina", pero nada del HUD se inclina.
- **Borde izquierdo alineado con `POSITION`** (x ≈ 27 sobre 1280×720, los 40 px de `Hud.Margin` en 1920×1080), no a 40 px sobre 1280×720. La altura es la de la spec. El minimapa irá igual.
- Lo concreta el agente: proyección en planta con el rumbo del morro y altura en vertical (con el plano de la nave, un peralte haría desaparecer naves de la misma pista). Solo el haz va recortado al círculo: un eco a más de ~113 m sobresale hasta 3,4 px, porque `clip_children` obligaría a redibujar por un búfer aparte.
- Las naves lejanas (+920 y −1550 m) solo son lejanas en `circuit_01`: en `test_oval` la vuelta cerrada deja una a ~50 m. Se solapan con tu casco al apartarse a 3,8 m, porque VECTOR mide 3,4 m de semiancho; no hay colisión.
- Medido en cabina de HAMMER sin daño, a 144 Hz: ningún frame lento, peor frame 15,5 ms con radar y 15,2 ms sin él. Para medir, usa `Time.get_ticks_usec`: el `delta` de `_process` sale suavizado. La carrera arranca en persecución: C pasa a cabina.
- Parámetros en el grupo **Radar** de `Main`.

## Radar: etapa 2, minimapa

(spec `docs/radar-minimapa.md` v1.0, rama `feature/radar-minimap`, versión 0.14.3): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Para el jugador aparece el minimapa bajo la posición, en todas las vistas y modos; no sale en resultados.

- Centro a x ≈ 105 (alineado con `POSITION`, como el radar), borde de arriba a 78 px sobre 1280×720. En TIME TRIAL la cabecera queda justo encima, sin tocarlo.
- **Escala radio / 450 m**, no (radio − 4) / 450 como en la página: lo dicen el texto de la spec, su prueba 5 y el prototipo de la cabina 3D, cuya prueba 10 pide las mismas posiciones.
- **Raya de meta con ±3 semianchos reales**: ±60 m, unos 21 px en total. En la página del radar son ±33 m y en el prototipo de la cabina ±30 m, porque sus pistas son más estrechas.
- Sin `clip_children`: el trazado se recorta por cálculo. Las puntas de la banda y los puntos de las naves pueden sobresalir unos píxeles al cruzar el borde en diagonal. Una nave cuyo centro queda fuera no se dibuja.
- `AUTOPILOT` pasa debajo del minimapa. El panel F9 lo tapa mientras está abierto (solo depuración).
- Medido en cabina de HAMMER sin daño, 15 s por caso, a 144 Hz: con radar y minimapa 2 frames lentos y 23,4 ms el peor; sin ellos 1 y 34,3 ms. Sin vsync, 1,74 ms de media frente a 1,51 ms: unos 0,24 ms por frame. No se ha probado en un PC flojo. Para medir, ninguna captura dentro de la ventana medida: guardar el PNG cuesta ~75 ms.
- `RadarSweep` es uno solo, así que el radar sigue igual al cambiar de cámara o de pantalla (la cabina 3D lo dibuja en la suya).

## Cabina 3D de VECTOR: etapa 1, Blender

(spec `docs/cabinas-3d-1-vector.md` v1.2, rama `feature/cockpit-3d-vector`; la versión sube a 0.14.4 en la etapa 3): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador no cambia nada: el juego aún no usa el modelo.

- `art/blender/cockpit_vector.py` traduce `buildCockpit()` de `designs/cabina-3d-vector-radar.html` (colocación 1, sin intercambiar) y `art/blender/lib/` tiene lo común para BLADE y HAMMER: `geometry` (mismas mallas que three.js, sin Blender), `textures`, `builder` y `blender_io` (BLADE añade los suyos, ver su etapa 1). **El script es la fuente**: el `.blend` se regenera y lo que se cambie a mano en él se pierde. `art/.gdignore` evita que Godot importe lo de esa carpeta.
- Salida en `assets/cockpits/`: `cockpit_vector.glb` (38.515 triángulos, 3,4 MB), `cockpit_vector.manifest.json` y `cockpit_env.png`. Godot, al importar el `.glb`, saca sus 13 texturas ahí como `cockpit_vector_T_*.png`: son copias, unos 1,2 MB repetidos, y se dejan así porque Godot les genera mipmaps y las comprime.
- Comprobado: las 13 texturas son idénticas byte a byte a las del prototipo, comparadas ejecutando su código en Node; dos ejecuciones dan el mismo `.glb` y el mismo panorama; el script falla si falta una de las 50 piezas del contrato o si los ejes no cuadran.
- Se aparta de la spec o la concreta: las piezas no vivas van juntas por zona y material (76 mallas, para reducir llamadas de dibujo), sin un objeto vacío por grupo; las cajas redondeadas salen de la fórmula de three.js, sin modificador; cada pieza viva tiene su material (`M_Emissive_ShiftGreen_ShiftLight_00`, `M_Screen_Screen_L`).
- Capturas con Eevee y vista Filmic (esta instalación no ofrece ACES), solo para mirar: el morro sale más claro porque los reflejos ×0,35 los aplica Godot. El panorama va con Cycles, porque Eevee no tiene cámara panorámica; su centro mira a −Z, y en Godot hay que comprobar si el cielo necesita girarse.
- Trampas ya resueltas: una matriz pasada a Blender como lista se lee por columnas (hay que usar `mathutils.Matrix`), y Cycles guarda su tiempo de render en el PNG, así que el script quita esos textos para que el archivo no cambie.

## Cabina 3D de VECTOR: etapa 2, Godot

(spec `docs/cabinas-3d-1-vector.md` v1.2, rama `feature/cockpit-3d-vector`; la versión sube a 0.14.4 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: VECTOR en cabina lleva la cabina 3D, con pantallas de prueba y el HUD de pantalla todavía visible. BLADE y HAMMER siguen con su capa 2D. La capa 2D de VECTOR ya no se crea, y su código y su captura se quitan en la etapa 3. Sustituye a lo que las secciones anteriores dicen del encuadre de VECTOR.

- **Decisión del usuario, encuadre B**: la cámara del mundo de VECTOR es la del prototipo, con el ojo a 1,45 m de la pista (`Eye.Y` = −0,55), FOV 70 y sin inclinar. BLADE y HAMMER salen de `CockpitFraming.For2DCockpit`: **no pueden copiar el encuadre de VECTOR**, y tampoco su `Cockpit3D` (van con `Cockpit3D = null`, porque su perfil es una copia del de VECTOR). Límite conocido: desde los puestos de delante, el semáforo puede salirse por arriba.
- El grupo **Cabina 3D** del `Player` tiene luces, FOV, balanceo, vibración, contragiro, empuje del boost, glow y brillo de las pantallas (valores finales, en la etapa 3).
- Lo que glTF no trae, en `Cockpit3DView`: barniz (Godot no lee `KHR_materials_clearcoat`), metal por material (la textura de rugosidad es gris y se leería como metal), reflejos ×0,35 (bajando `MetallicSpecular` y `Clearcoat`, porque Godot no tiene intensidad de reflejos por material), manchas en suma y sombras.
- Exposición **1,75**: el ACES de three.js divide entre 0,6 y el de Godot no, así que el 1,05 del prototipo se quedaba oscuro. Imagen del `SubViewport` con mezcla premultiplicada: así no salen bordes raros y el halo se ve sobre el mundo. Con fondo transparente, Godot no pinta el cielo, pero lo sigue usando para los reflejos.
- Medido en VECTOR en cabina, daño 3, 15 s, 144 Hz: 144 FPS, ningún frame lento, peor frame 12,5 ms (con la 2D, 14,9 ms). Sin vsync, 1,87 ms de media frente a 1,39 ms. C no da tirones, ni la primera vez (9,6 ms); F10 de VECTOR a BLADE, 56 ms, solo depuración. Sin medir aún con radar y minimapa vivos, y sin probar en un PC flojo. Para medir, ninguna captura dentro de la ventana y `Select-Object -First` no sirve para filtrar la consola: corta el proceso.
- Pendiente: sin antialiasing, como el resto del juego, se notan los dientes de sierra en los bordes de la cabina. Sin ajustes de exportación todavía: cuando los haya, hay que incluir `*.json` para el manifiesto. El giro del panorama (180°) sale de la fórmula de Godot y no se ha comprobado aparte: se nota poco, porque casi es simétrico.

## Cabina 3D de VECTOR: etapa 3, HUD y luces

(spec `docs/cabinas-3d-1-vector.md` v1.3, rama `feature/cockpit-3d-vector`, versión 0.14.4): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen de la cabina 2D de VECTOR (`VectorCockpit` ya no existe; su diseño sigue en `designs/`), de sus 131 aristas y de las pantallas de prueba. En la cabina de VECTOR, velocidad, boost, daño, radar y minimapa salen en sus pantallas y no en el HUD; en la cámara exterior, como siempre. BLADE y HAMMER no cambian.

- Pantallas grandes: `drawLeft` y `drawRight` del prototipo, en Rajdhani Bold, con lo fijo aparte; solo se pintan si cambia lo que enseñan (`RacingScreenCanvas.Commit` + `SubViewport` en `Once`). Pequeñas: `RadarView` y `MinimapView` reutilizados, cada frame y solo en la vista de cabina. El estado es `CockpitHudState`, con `CockpitHudLook` para lo apagado de cada estilo.
- Parpadeo con daño: `EdgeFlicker` con una "arista" por luz (11, `Accent_*` y `Led_*`), bajando al 20 %. Shift lights con intensidades constantes, sin Inspector: casi salen blancas, con el color en el halo.
- **Luces ajustadas midiendo 16 zonas contra el prototipo**, a petición del usuario: principal 0,65, pantallas 0,2 y 0,13, glow 0,8, boost 0,85, daño 0,7. Se añaden `Cockpit3DClearcoat`, `Cockpit3DGlowWide`, `Cockpit3DReflections` y `Cockpit3DCarbonSpecular`. **`Cockpit3DClearcoat` no puede pasar de 1**: la consola se queda negra. El limitador de rugosidad está apagado en `project.godot`: apagaba el carbono, y a cambio puede centellear algo más con la vibración. Diferencias que quedan en la spec, sección 13.
- Para comparar con el prototipo: en el navegador hay que tener activos `CÁMARA PROPIA` y `AUTO`, y copiar el lienzo en un `requestAnimationFrame` doble con `drawImage` para leer sus píxeles. Con la pestaña en segundo plano va a saltos.
- Medido en VECTOR en cabina, daño 3, 15 s, 144 Hz: 144 FPS, ningún frame lento, peor frame 13 ms. Sin vsync, 1,90 ms de media (2D: 1,39 ms). El primer C de la carrera da un frame de 17 ms; los siguientes no pasan de 9 ms. No se ha probado en un PC flojo.
- El usuario no ha pedido cambiar el empuje del boost (`Cockpit3DBoostPush`, 5 cm), aunque se nota bastante con la cabina tan cerca del ojo. Sin comprobar en el juego: el arco rojo de nave pegada en la pantalla del radar (sí en tests).

## Cabina 3D de BLADE: etapa 1, Blender

(spec `docs/cabinas-3d-2-blade.md` v1.0, rama `feature/cockpit-3d-blade`; la versión sube a 0.14.5 en la etapa 3): hecha y validada por el usuario mirando las capturas, el `.blend` y el prototipo. Para el jugador no cambia nada: el juego aún no usa el modelo (BLADE sigue con la Burbuja 2D).

- `art/blender/cockpit_blade.py` traduce `buildCockpit(4)` de `designs/cabina-3d-blade.html` (disposición 4 · DEFINITIVA; las 1–3 se quedan como diseño). Estilo MILITAR: pintura gris verdosa con desconchones, pintura rugosa negra, antideslizante, pavonado y franjas de peligro.
- **El prototipo de BLADE no usa las piezas ni el ruido del de VECTOR**: su `B` pasa todo por `boxUV`, `beam` lleva la caja a lo largo de su Z, la tira parte los cuadriláteros por la otra diagonal, las piezas cuelgan de grupos con `lookAt` y `mkRng` / `valueNoise` / `fbm` son otros. Por eso van aparte, sin tocar lo de VECTOR: `lib/blade_builder.py` y `lib/textures_military.py`; `lib/geometry.py` solo gana `sphere_section` (cúpula) y `strip_ab`. Para una cabina nueva, mirar antes si su prototipo usa las piezas de uno u otro.
- Salida en `assets/cockpits/`: `cockpit_blade.glb` (66.614 triángulos, 7,6 MB: pesan los mapas de relieve finos del antideslizante y de la pintura rugosa), `cockpit_blade.manifest.json` y `cockpit_blade_env.png` (panorama propio: su `buildEnv` no es el de VECTOR). Godot saca 20 texturas como `cockpit_blade_T_*.png`. Las texturas sueltas de Blender van en `art/blender/out/textures/blade/`, porque algunas se llaman igual que las de VECTOR.
- El manifiesto tiene el formato del de VECTOR (`lowReflectionMaterials` con `M_PaintNose` × 0,5) y tres datos más para la etapa 2: `reflections` (morro 0,5, cristal 1,3, cristal HUD 1,5), `transparentMaterials` y `M_ScreenHUD` entre los materiales en suma. `M_PaintDark` lleva el tinte del prototipo metido en su propia textura.
- Como en VECTOR, las piezas no vivas van juntas por zona, material y sombra (las sin sombra en objetos `*_NoShadow`, apuntados en `noShadow`), sin un vacío por grupo: `Plate` cuelga de `Dash`, no de `Dash_Plate`. Cada pieza viva lleva su material (`M_Screen_Radar`, `M_Lamp_Caution`, `M_Emissive_Accent_Accent_Radar`…).
- **Añadido sobre el prototipo**, pedido por el usuario porque el frontal quedaba vacío (spec 3.4): a cada lado de las cajas, placa de interruptores con 2 × 3 palancas, guardas compartidas y selector giratorio; tapa de seguridad a franjas en la izquierda y segundo selector en la derecha; juntas y remaches en el frontal. Las piezas pequeñas del añadido llevan caja de 1 segmento y esferas bajas: +8.000 triángulos (eran ~30.000). También está en el prototipo, solo en la disposición 4, y publicado en su artefacto (`https://claude.ai/artifact/GCa5iSJfY4h5rEShCquCPp`).
- Comprobado: dos ejecuciones dan el mismo `.glb`; el script falla con mensaje claro si falta una pieza del contrato (probado con una copia que pedía una inventada) o si los ejes no cuadran (morro −4,750, sonda −5,480, arco 0,456); pantallas, pilotos y placa miden lo de la tabla; el `.glb` y el panorama de VECTOR no cambian.
- En las capturas, pantallas, pilotos y placa salen negros (los pinta Godot) y el cristal HUD se oculta, porque sin el modo suma es un rectángulo negro. Salen más oscuras que el prototipo, que tiene la ciudad iluminada.
- Inventario para la etapa 2: el ojo de BLADE irá a 0,90 m de la pista (`Eye.Y` = −1,10; VECTOR −0,55, con la nave a 2 m); `CockpitFraming.PitchDegrees` ya existe; `Cockpit3DView`, `Cockpit3DPieces` y `CockpitManifest.Missing` están escritos para VECTOR (paleta de carreras, dos tipos de pantalla, shift lights) y hay que generalizarlos; la Burbuja 2D es `BladeCockpit.cs` más su parte en `CockpitTests`. La spec corregida: F6 (no F7) para las naves de prueba y HAMMER con su −8° de siempre.

## Cabina 3D de BLADE: etapa 2, Godot

(spec `docs/cabinas-3d-2-blade.md` v1.0, rama `feature/cockpit-3d-blade`; la versión sube a 0.14.5 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: BLADE en cabina lleva la cabina 3D militar, con pantallas de prueba (`SPD`, `RADAR`, `MAP` y `HUD` en el cristal) y el HUD de pantalla todavía visible. La Burbuja 2D ya no se usa (`BuildCockpit` sigue en el perfil hasta la etapa 3). VECTOR y HAMMER no cambian. Sustituye a lo que las secciones anteriores dicen del ojo de BLADE (0,279 m, FOV 80, −8°) y de que `Cockpit3DView` sea solo de VECTOR.

- **`Cockpit3DView` ya no sabe de ninguna nave**: piezas, pantallas, luces, colores de escena, factor de la luz de daño (3 en VECTOR, 1,2 en BLADE) y fuente salen de `Cockpit3DLayout`. Las pantallas tienen contenido (`RacingLeft`, `RacingRight`, `Radar`, `Minimap`, `Test`); las de prueba y los textos fijos se pintan una vez (`UpdateMode.Once` al enseñarse). El manifiesto aplica reflejos por material (sin poder pasar de 1 en `Metallic` ni `MetallicSpecular`) y transparencias sin escribir profundidad.
- Ojo de BLADE a 0,90 m (`Eye.Y` = −1,10), FOV 70 e inclinación −0,10 rad (−5,73°), en las dos cámaras: la de la cabina 3D la suma a su movimiento con `CockpitCameraMotion.Pitched`. `CockpitFraming.PitchRadians` es la única conversión que usan las dos.
- Luces: **las del Inspector de VECTOR**, porque los dos prototipos montan las mismas; cambian los colores de escena (ambiente `#1C221C`, pantallas `#CFFFC0`, boost `#FFA040`, daño `#FF4D3A`) y la luz de cada pantalla (`LargeScreenLight` × 0,1 × área / 0,017: 0,14 el radar, 0,086 las laterales). La spec pedía ajustarlas a ojo con su propio grupo del Inspector; el usuario lo dio por bueno sin tocarlas. No hay grupo de BLADE.
- Pilotos MASTER y placa: `SubViewport` de 256 × 112 / 256 × 32 con su texto en Share Tech Mono (negrita = `VariationEmbolden` 0,6). Pilotos sin luz y apagados (color × 0,12); la placa usa el material del modelo con el texto como color.
- **Trampa ya resuelta**: el cristal HUD va en suma, pero su lienzo con fondo negro opaco tapaba el mundo, porque la cabina se junta con él por alfa. Su `SubViewport` lleva fondo transparente y la imagen de prueba no pinta fondo. Godot no permite quitar el tonemap a un solo material, así que el cristal HUD sí lo lleva (en el prototipo no).
- Comprobado: VECTOR y HAMMER idénticos al píxel antes y después (cámara exterior y cabina, TIME TRIAL con `--fixed-fps 60`). F10 pasa VECTOR → BLADE 3D → HAMMER 2D → VECTOR en plena carrera. BLADE en cabina a 144 Hz: ningún frame lento en 6 s y peor frame 11,5 ms (otra pasada, uno de 19 ms; VECTOR también da uno suelto de ~20 ms). No se ha probado en un PC flojo.
- Límites conocidos: las luces de posición del morro salen casi blancas con el glow.

## Cabina 3D de BLADE: etapa 3, HUD y luces

(spec `docs/cabinas-3d-2-blade.md` v1.0, rama `feature/cockpit-3d-blade`, versión 0.14.5): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que la etapa 2 dice de las pantallas de prueba, del HUD de pantalla visible en la cabina de BLADE y de que `BuildCockpit` siga en su perfil: la Burbuja 2D (`BladeCockpit`) ya no existe y su parte de la captura `cockpit_reference.json` tampoco; su diseño sigue en `designs/`. En la cabina de BLADE, velocidad, boost, daño, radar y minimapa salen en sus pantallas y no en el HUD; en la cámara exterior, como siempre.

- Pantallas, de `drawCombiner`, `drawSpeed3`, `drawRadar3` y `drawMap3` del prototipo, en Share Tech Mono: **cristal HUD** (cinta de rumbo, cinta de velocidad a 1,7 px por km/h con su caja, marcador de trayectoria × 34 px, galones de boost y `TOP`), **velocidad** (número, escala con la línea de la punta, celdas de boost y columna de daño), **radar** (el de siempre con `RadarStyle.MilitaryScreen`: centro (256, 236), radio 160, diagonales; encima, cinta de rumbo, rótulos 40 / 80 / 120, `TGT`, `NRST` y los botones) y **mapa** (`MinimapStyle.MilitaryScreen`, ventana en (150, 182) con radio 128, `450 M` y la barra de progreso con `LAP n/m` y el porcentaje). Cristal HUD y velocidad solo se pintan si cambian; lo vivo del radar y del mapa, cada frame en la vista de cabina.
- Datos nuevos de `CockpitHudInput`: rumbo (0 hacia −Z, en sentido horario), giro (−`Dynamics.Steer`: la pantalla gira positivo a la derecha), texto de la vuelta (el mismo del HUD, que `Main` pasa con `Player.SetCockpitLap`) y lo recorrido de la vuelta (`Player.TrackDistance` / `Track.LapLength`).
- Colores militares con el estado de siempre (`CockpitHudState` con `MilitaryPalette.Role` y `Look`): carga llena en fósforo y cooldown en ámbar gracias a `FullOrbColor` y `CooldownOrbColor`, que en VECTOR (`RacingPalette.Look`) están puestos en naranja a propósito (sin ponerlos, el enum valdría cian). El apagado tenue (dim) es el rol `PanelDark`.
- Pilotos MASTER (`MasterLamps`): CAUTION × 2,2 con daño ≥ 1, WARN × 2,6 con daño 3 y `BlinkOn`, si no × 0,12; en TIME TRIAL apagados. El brillo de las pantallas de BLADE es `ScreenBrightness` × (0,8 + 0,4 × brillo) (`BrightnessFollowsGlow`); el de VECTOR sigue fijo.
- Diferencias con el prototipo: galones y triángulos sin halo (los rellenos no lo llevan); del triángulo de la punta en la cinta solo asoma la punta, porque el prototipo lo recorta; con daño 3 parpadea también el borde de los bloques, no solo el relleno (el estado es común a todas las cabinas).
- Comprobado: VECTOR y HAMMER idénticos al píxel al commit de la etapa 2, también conduciendo con el piloto, naves de prueba y radar vivo (TIME TRIAL, `--fixed-fps 60`, seis capturas). BLADE conduciendo en cabina, 8 s a 144 Hz: ningún frame lento y peor frame 7,8 ms, en RACE y en TIME TRIAL. Con daño solo lo ha visto el usuario: el piloto no choca.

## Cabina 3D de HAMMER: etapa 1, Blender

(spec `docs/cabinas-3d-3-hammer.md` v1.0, rama `feature/cockpit-3d-hammer`; la versión sube a 0.14.6 en la etapa 3): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador no cambia nada: el juego aún no usa el modelo (HAMMER sigue con el Búnker 2D).

- `art/blender/cockpit_hammer.py` traduce `buildCockpit()` con `VARIANT = 2` (COLGANTE) de `designs/cabina-3d-hammer.html`; las disposiciones 1 MANÓMETROS y 3 OPERARIO se quedan como diseño. Estilo INDUSTRIAL: chapa pintada atornillada, acero gastado, chapa lagrimada, franjas, cables y tubería.
- **El prototipo de HAMMER usa las mismas piezas `B`, el mismo ruido y el mismo `buildEnv` que el de BLADE** (comparado con `diff`): reutiliza `lib/blade_builder.py` y el ruido de `lib/textures_military.py` sin tocarlos, y **el panorama de BLADE** (`cockpit_blade_env.png`, apuntado en el campo `environment` del manifiesto). Lo nuevo: `lib/textures_industrial.py` (`scratch_map`, `plate_set` ×3, `steel_set`, `tread_set`, `hazard_set`; su franja no es la de BLADE) y, en `lib/geometry.py`, `torus` (con arco) y `circle`.
- Salida en `assets/cockpits/`: `cockpit_hammer.glb` (41.030 triángulos, 5,1 MB) y `cockpit_hammer.manifest.json` (39 piezas del contrato, formato de BLADE: reflejos `M_PaintNose` 0,6, `M_CrtGlass` 1,4, `M_Glass` 1,3; suma `M_GlassSmudge` 0,06; transparencias). Godot saca 19 texturas como `cockpit_hammer_T_*.png`; las sueltas de Blender van en `art/blender/out/textures/hammer/`.
- Se exporta en reposo: setas con la carga llena (`#FFB000` × 1,7), balizas apagadas (× 0,05), acentos 1,4, balizas del morro y del canard 3, LEDs del panel 1,5. Cada luz viva, pantalla, rótulo y esfera lleva su material (`M_Lamp_Lamp_Boost_1`, `M_Beacon_Beacon_Boost_Lens`, `M_Label_Plate`, `M_Label_Gauge_Hyd_Face`…): `M_Plate` es la chapa oliva, no la placa. Los rótulos se renombran (`Label_Boost_1…3`, `Label_Aux`). `Plate` cuelga de `Frame`, no de `Header_Plate`, como en BLADE.
- Concreta la spec: jaulas de las balizas y abrazaderas de la tubería sin sombra, porque en el prototipo son mallas sueltas (sin `castShadow`) y sin `boxUV`.
- Comprobado: las siete texturas idénticas byte a byte a las del prototipo (todos los píxeles, ejecutando sus generadores con Node); ejes (morro z −2,550, canard ±2,500 / −1,120, bloque colgante (0, 0,205, −0,535), larguero y 0,370); dos ejecuciones dan el mismo `.glb`; falla con mensaje claro si falta una pieza del contrato; `.glb` de VECTOR y BLADE y panorama sin cambios. Comparado con el prototipo desde el ojo: todo en su sitio.
- En las capturas, pantallas negras (las pinta Godot), setas sin halo y un punto de luz de cada pantalla en el cristal de su CRT: es lo que avisa la spec (4.3) y se resuelve en Godot.
- Inventario para la etapa 2: el ojo de HAMMER pasa de 2,63 m, FOV 80 y −8° (Búnker 2D) a 2,03 m (`Eye.Y` = 0,03), FOV 70 y −4,9°; `Cockpit3DView` ya es genérico, pero faltan luces de estado con color cambiante (setas y balizas; `MasterLamps` solo cambia la intensidad) y ecos y naves cuadrados en `RadarDrawing` y `MinimapDrawing` (hoy son discos); la fuente VT323 no está en el proyecto; los tintes de los bordes ya los pinta `Cockpit3DView`, pero su textura sale de `CockpitPainter.TextureOf`. La spec dice `design/` (es `designs/`) y F7 para las naves de prueba (es F6).

## Cabina 3D de HAMMER: etapa 2, Godot

(spec `docs/cabinas-3d-3-hammer.md` v1.0, rama `feature/cockpit-3d-hammer`; la versión sube a 0.14.6 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: HAMMER en cabina lleva la cabina 3D industrial, con pantallas de prueba (`RADAR`, `HULL`, `MAP` en el bloque colgante y `SPD` en la tira) y el HUD de pantalla todavía visible (`ScreensShowHud` en false). El Búnker 2D ya no lo usa ninguna nave (`BuildCockpit` es null en las tres; `HammerCockpit` y sus pruebas siguen hasta la etapa 3, que las construyen directamente). VECTOR y BLADE no cambian. Sustituye a lo que las secciones anteriores dicen del ojo de HAMMER (0,63 m, FOV 80, −8°).

- Ojo de HAMMER a 2,03 m (`Eye.Y` = 0,03, `Eye.Z` = −1,2), FOV 70 e inclinación −0,085 rad (−4,9°), en las dos cámaras de cabina. Panorama: `cockpit_blade_env.png`.
- `Cockpit3DView` sigue sin saber de ninguna nave. Gana el contenido `Test` (imagen de prueba pintada una vez, con su rótulo en `Cockpit3DScreen.TestLabel`), las esferas de los relojes (`Cockpit3DLayout.Gauges`: `HYD` al 62 % y `TEMP` al 38 %, sobre el material del modelo como la placa) y, en `Cockpit3DScene`, color de la lámpara, fuerzas de hemisferio y ambiente y factores de la luz principal y de la lámpara sobre el Inspector. Por defecto valen lo de VECTOR (0,6 / 0,45, factor 1, lámpara del color de la principal): **VECTOR y BLADE salen idénticos al píxel** al commit de la etapa 1 (cabina parada, conduciendo y exterior, TIME TRIAL, `--fixed-fps 60`).
- Textos fijos como `labelPlane`: lienzo de 256 px de ancho y alto max(16, redondeo(256 × alto / ancho)), letra del 62 % (placa 256 × 32 a 20 px, `BST n` 256 × 75 a 47, `Label_Aux` 256 × 17 a 11), Share Tech Mono, línea base en el centro + 1 + 0,3 × la letra (la de la placa de BLADE).
- **Luces ajustadas midiendo zonas contra el prototipo**: luz principal × 0,5 y lámpara × 3 sobre las del Inspector (`IndustrialKeyFactor`, `IndustrialLampFactor`). Con las proporciones de los prototipos (2,2 / 2,6 y 0,9 / 0,08) la cabina salía mucho más clara, sobre todo el salpicadero por la lámpara. Seis de ocho zonas quedan a ±2 niveles; el pilar derecho sale algo más claro y la franja bajo el bloque colgante, más oscura. Sin grupo propio en el Inspector, como BLADE: el usuario lo dio por bueno. Hemisferio 0,55 y ambiente 0,5, los del prototipo. Para medir: las zonas no pueden pisar el HUD de pantalla ni las letras de prueba.
- Las setas se ven con la carga llena (× 1,7 del manifiesto): algo más de halo que en el prototipo, que también las quema; se ajustan en la etapa 3. El punto de luz de cada pantalla en el cristal de su CRT no se ve: no hizo falta tocar la máscara de luces.
- Medido en HAMMER en cabina conduciendo, 10 s a 144 Hz: 144 FPS, ningún frame lento y peor frame 12,7 ms en dos pasadas (en otra, uno suelto de 17,6 ms). Sin vsync, 2,11 ms de media (Búnker 2D: 1,39 ms). No se ha probado en un PC flojo.
- Con el prototipo en el panel del navegador oculto, `requestAnimationFrame` no corre y no se puede leer su lienzo: se comparó con una captura del panel.

## Cabina 3D de HAMMER: etapa 3, HUD y luces

(spec `docs/cabinas-3d-3-hammer.md` v1.0, rama `feature/cockpit-3d-hammer`, versión 0.14.6): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec y las cabinas 3D: **ya no hay capa de cabina 2D**. Sustituye a lo que las secciones anteriores dicen de las pantallas de prueba de HAMMER, de su HUD de pantalla en cabina, del Búnker 2D y de toda la capa 2D (sus primitivas, tramos, textura común, `AddDetail`, aristas por cabina, `Offset` en la cámara exterior, `For2DCockpit` y los tonos `Palette.Cockpit*`): su diseño sigue en `designs/`. En la cabina de HAMMER, velocidad, boost, daño, radar y minimapa salen en sus pantallas y no en el HUD; en la cámara exterior, como siempre.

- Pantallas CRT, de `drawSpeed2`, `drawDamage2`, `drawRadar2` y `drawMap2` del prototipo, en **VT323** (`assets/fonts/VT323-Regular.ttf`, bajada del repositorio de Google Fonts con su `VT323-OFL.txt`): **tira** (48 segmentos encendidos = redondeo(48 × f), marca de TOP, número y texto del boost en crit / over / main), **casco** (tres sectores de abajo arriba, parpadeo 100 % / 25 % con daño 3, en TIME TRIAL apagados con borde dim y sin texto), **radar** (`RadarStyle.IndustrialScreen`: centro (192, 158), radio 112, ecos cuadrados de 6,05 / 7,7 px; `TGT` y la más cercana) y **mapa** (`MinimapStyle.IndustrialScreen`: ventana en (192, 146), radio 104, naves cuadradas; barra de la vuelta). Encima de todo, el efecto CRT (viñeta radial —textura hecha una vez por tamaño en `RacingScreenCanvas`, con `IndustrialScreenDrawing.VignetteAlpha`— y banda de 6 px a 60 px/s con el tiempo de la cabina). Las cuatro se repintan cada frame en la vista de cabina, porque la banda baja siempre. Rótulos y relojes siguen en Share Tech Mono (`Cockpit3DLayout.LabelFont`).
- Setas y balizas (`IndustrialLamps`, `Cockpit3DStatusLamp`): color e intensidad de su emisión según el estado; no titilan con el daño. **Setas ajustadas midiendo el halo contra el prototipo**: llena **1,25** y bloqueada **1,5** (la spec dice 1,7 y 2,0: con el glow de Godot daban el doble de halo); cooldown 0,6 y vacía 0,25. Balizas: ámbar 4 ± 1,5 × sen(20 t) con el boost; roja 5 fija con daño 2 y con el parpadeo con daño 3; apagadas 0,05. Grupo **Cabina 3D: HAMMER** del Inspector del `Player`.
- Capa 2D fuera, con el permiso del usuario: `CockpitLayer`, `CockpitDrawRun`, `CockpitPainter`, `CockpitSpriteAtlas`, `CockpitKit`, `HammerCockpit`, `CockpitPalette`, `CockpitElements`, `CockpitHudPieces`, `CockpitHudLook.Default`, `BuildCockpit`, `For2DCockpit`, `Palette.Cockpit*`, `CockpitTests` y `cockpit_reference.json`. Se quedan `CockpitHudState` (ahora siempre con paleta y `Look` del estilo; sus pruebas, en `CockpitHudStateTests` con los colores de VECTOR) y `CockpitColor`, recortado a los ocho roles que se usan (`PanelDark` pasa a ser `Dim`). Los tintes de boost y daño, con el mismo degradado de antes, en `CockpitTints`. `Cockpit3D` es obligatorio en el perfil y `CockpitViewRules` ya no tiene campo de la capa 2D (`For(view, screensShowHud)`).
- Comprobado: VECTOR y BLADE idénticos al píxel al commit de la etapa 2 en diez capturas (TIME TRIAL con `--fixed-fps 60`: cabina parada, tres cargas, boost con su tinte, piloto con naves de prueba y exterior). HAMMER en el juego: pantallas vivas, carga llena, boost (`ACTIVE`, seta gastada vacía, otras en cooldown, baliza ámbar) y, en RACE, daño 2 y 3 forzados con una sonda temporal. En cabina con naves de prueba, a 144 Hz: 144 FPS; sin vsync, 2,09 ms de media, igual que en la etapa 2; un frame suelto de ~20 ms cada dos pasadas, igual antes que ahora. No se ha probado en un PC flojo.
- Para pruebas automáticas: el piloto ignora el teclado, así que el boost se prueba sin él; para tener cargas o daño al momento, una sonda C# temporal con reflexión (`Player._physics.Boost.Reset` con `BoostInitialCharges` y `Main._damage.AddImpact`). Lo que se pone con `set()` desde GDScript en las exportaciones no sobrevive a la salida lanzada.
- Diferencias con el prototipo: la nave propia del radar y del minimapa es la flecha del juego (la de BLADE). Sin comprobar en el juego: el arco rojo de nave pegada (sí en tests).

## Casco 3D de VECTOR: etapa 1, Blender

(spec `docs/cascos-3d-1-vector.md` v1.0, rama `feature/hull-3d-vector`; la versión sube a 0.14.7 en la etapa 4): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador no cambia nada: el juego aún no usa el modelo (VECTOR sigue con su casco wireframe).

- `art/blender/hull_vector.py` traduce `buildHull()` con `VAR = 3` (NOCTURNA) y `SPAN = 2.6` de `designs/casco-3d-vector.html`, más la geometría de `addLivery()` (los dibujos de las calcomanías los pondrá Godot). La spec dice `design/` (es `designs/`). **El script es la fuente**: el `.blend` se regenera.
- Lo nuevo de `lib/`: `hull_geometry.py` (perfil Hermite del fuselaje, superelipse n = 1,7, piel, cúpula, tapa, ala NACA, deriva extruida con bisel, splitter, torno, octógonos de góndola y tobera, rectángulo redondeado, caja y tubo cerrado de la junta) y `textures_hull.py` (carbono ×2, pintura neutra, aluminio y titanio cepillados, ruido y máscaras de quemaduras, textura de prueba de las calcomanías). **Sus texturas usan el mismo ruido que BLADE y HAMMER** (`textures_military`, sin tocarlo). `blender_io.mesh_object` gana `uv2_scale` opcional (segunda capa `UV2`): sin él, las cabinas no cambian.
- Salida en `assets/ships/`: `hull_vector.glb` (2,9 MB, 23.588 triángulos sin librea y 27.392 con ella; 57 mallas), `hull_vector.manifest.json` y `hull_scorch_1/2/3.png` (gris). Medidas sin librea: z −4,00 → 3,31 (7,310 m), semiancho **2,634** (lo da el filo luminoso de la deriva), y −0,31 → 0,705.
- **Se aparta de la spec**: el panorama de reflejos es `cockpit_blade_env.png`, no `cockpit_env.png` (el `buildEnv` del prototipo del casco es el de BLADE, semilla 77; manda el prototipo). Como en las cabinas, lo que no está en el contrato va junto por zona, material y sombra (`Pod_L_M_Titanium`…). Las calcomanías comparten material por tipo (`M_Decal_Number`, `_Sponsor`, `_Checker`) y salen negras y opacas en el modelo.
- glTF lleva el barniz (`KHR_materials_clearcoat`, que Godot no lee), el color de la pintura como factor y la normal × 0,4; no lleva la iridiscencia, el factor 1,7 de rugosidad de `M_Paint` ni los reflejos × 1,8 de la cúpula: van en el manifiesto, con barniz, transparencias, materiales con quemaduras, piezas sin sombra, vacíos y caja con y sin librea.
- Comprobado: las 15 texturas y el ruido de las quemaduras, idénticos byte a byte al prototipo (todos los píxeles, ejecutando su código con Node); medidas de la sección 3.3 dentro de su margen (el script falla si no, o si falta una pieza del contrato); dos ejecuciones dan el mismo `.glb`; los `.glb` de las tres cabinas no cambian. Todas las calcomanías, derechas y sin espejo con la textura de prueba. No se ha comparado con el prototipo en el navegador del panel (no se pudo arrancar el servidor local); las capturas van con Eevee y Filmic, sin bloom.
- **Decisión del usuario**: llamas y estelas no van en las specs de los cascos (se harán aparte, con `efectos-velocidad`); en la etapa 2 no se colocan ni se achata la boca. Los vacíos `Exhaust_*`, `Trail_*` y `Smoke` siguen en el modelo y en el manifiesto.
- Orbitron ya está en el proyecto (variable, peso 900), aunque la spec dice que falta.

## Casco 3D de VECTOR: etapa 2, el casco en carrera

(spec `docs/cascos-3d-1-vector.md` v1.0, rama `feature/hull-3d-vector`): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: VECTOR lleva el casco 3D (GRAFITO lisa) en la cámara exterior; en cabina no se dibuja, ni él ni sus luces. BLADE y HAMMER, el fantasma, las naves de prueba, el menú y el holograma siguen con su wireframe. Sustituye a lo que las secciones anteriores dicen del semiancho de VECTOR (3,4 m): el de colisión es **2,63 m**; el wireframe, que sigue en el código y en su captura, llega a 3,4.

- Llamas, estelas y achatado de la boca no entran (decisión del usuario, etapa 1).
- Luces del prototipo **entre π** (`Hull3DSettings`, grupo **Casco 3D** del Inspector del `Player`): Godot no divide la luz difusa entre π y three.js sí; con los mismos números los titanios salían quemados. El mundo de carrera va sin tonemap (lineal) y con el glow de siempre: el casco no tiene el ACES del prototipo.
- Reflejos: el entorno de la carrera gana el panorama de BLADE como cielo solo para reflejos (el fondo sigue de color) y la luz ambiente del hemisferio. No cambia la pista porque todo el mundo de carrera es unshaded. Se pone en diferido desde el casco, porque la `WorldEnvironment` la crea `Main` después del `Player`.
- Importación del `.glb` sin LOD ni luz horneada (`meshes/generate_lods=false`, `meshes/light_baking=0`).
- Comprobado con sondas: casco en la parrilla y conduciendo, nada en cabina, F10 VECTOR → BLADE → HAMMER → VECTOR. Rendimiento en cámara exterior, 10 s conduciendo, antes y después: 144 FPS, ningún frame lento, peor frame 7,8 ms; sin vsync, 1,34 ms de media en los dos. No se ha probado en un PC flojo.
- Equilibrio (spec 4.6): en `circuit_01` sin boost VECTOR pasa de 40,550 a 40,450; BLADE −0,117 y HAMMER +0,333. La regla 2 sigue en ✓ (BLADE 2, VECTOR 1, HAMMER 1). Resuelto en la etapa 3 subiendo el margen de la regla 1, sin tocar ninguna nave.

## Casco 3D de VECTOR: etapa 3, pinturas, libreas y daño

(spec `docs/cascos-3d-1-vector.md` v1.0, rama `feature/hull-3d-vector`; la versión sube a 0.14.7 en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario con la cámara orbital. Sustituye a lo que las secciones anteriores dicen del margen de la regla 1 del equilibrio (0,3 s).

- **Decisión del usuario, cambia la spec 6 de naves**: la regla 1 del equilibrio pasa de ±0,3 a **±0,5 s** (`BalanceRules.Rule1Margin`), porque con las alas más cortas de VECTOR, HAMMER quedaba a +0,333. Ninguna nave cambia.
- Catálogo (`HullPaintCatalog`): las 20 pinturas y 7 acabados del prototipo, lisas y con librea; por defecto GRAFITO lisa. No se elige en ningún menú ni se guarda. **F5** / **Mayúsculas + F5** (decisión del usuario: F6 es de las naves de prueba; acciones `debug_hull_paint_next` / `_previous`, con las teclas exactas) recorren las 40 en el panel F9, que enseña `PAINT GRAFITO #07 · 21/40 · F5`. Se mantiene con RESTART y al cambiar de nave con F10.
- Rugosidad final del acabado, sin textura (Godot no admite el factor 1,7 del prototipo). Con librea, derivas, franjas y filete en BRILLO con su color; las calcomanías se pintan una vez por pintura en un `SubViewport` y comparten textura los dos lados; color del texto oscuro si R + G + B > 360.
- **Se aparta de la spec**: la iridiscencia (perla, camaleón y cúpula) es una pasada aditiva que cambia el color con el ángulo de vista, más fuerte en los bordes, ajustada a ojo (`IridescenceOfPaint` 0,16, `IridescenceOfCanopy` 0,18; `HullIridescence` en el grupo **Casco 3D**). Las quemaduras no vuelven mate lo quemado (el detalle de Godot solo cambia el color): la máscara también apaga la iridiscencia.
- Daño (solo RACE): quemaduras con `hull_scorch_N.png` en el alfa de una textura casi negra, por la UV2, preparadas al cargar para no dar tirones; humo 7 / 20 por segundo con niveles 2 / 3; **parpadeo con las reglas de `danos`** (decisión del usuario: los valores del grupo **Daños (parpadeo)** del `Player`, no los del prototipo) sobre las 14 luces, bajando al 20 %. `Spaceship.EdgeCount` vale 14 con casco 3D, así F10 rehace bien el parpadeo.
- Brillo de levitación: plano de 3,2 × 7,5 m sobre la pista bajo la nave, con la inclinación de la pista, 0,32 ± 0,06 × `HullHoverGlow` (grupo **Casco 3D**), apagándose hasta 3 m por encima de la altura de vuelo.
- Comprobado con sondas: las 40 pinturas, librea legible y sin espejo en los dos lados, daño 3 con quemaduras y humo, 5 de 14 luces apagadas como mucho con daño 3, pausa que lo congela todo. En la cresta de TEST HILLS VECTOR apenas sube unos centímetros, así que el apagado del brillo en el aire solo lo cubre la prueba. El humo tras la recolocación no se ha comprobado: al usuario le da igual, porque quiere un sistema de daños visuales más profundo en el futuro.
- **Para después** (decisión del usuario): luz de frenado en los pilotos traseros, con la spec de efectos (`efectos-velocidad`).
- Cámara orbital de depuración (`DebugOrbitCamera`, **F4**, acción `debug_orbit_camera`): añadida para poder validar el casco, porque la cámara de persecución solo lo enseña por detrás.

## Casco 3D de VECTOR: etapa 4, holograma

(spec `docs/cascos-3d-1-vector.md` v1.0, rama `feature/hull-3d-vector`, versión **0.14.7**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen de que el holograma es siempre wireframe, de su escala calculada con el casco de Vector y de las esferas (9,95 m de Vector como límite).

- SELECT SHIP enseña el casco 3D de VECTOR con GRAFITO lisa: el mismo `ShipHull3D` que en carrera, sin daño, humo ni brillo de levitación, y sin aristas lejanas tenues (eso sigue solo en el wireframe). Giro (`HologramSpin`) sin cambios. BLADE y HAMMER siguen con su holograma wireframe hasta sus specs de casco.
- Luces del casco fijas en el mundo del menú (respecto a la pantalla), el juego del prototipo girado media vuelta para que la principal llegue del lado de la cámara, que mira hacia −Z. Reflejos del mismo panorama. Sin ajustes propios en el Inspector: el usuario lo dio por bueno así.
- Escala fija: 480 px para los 6,8 m del VECTOR wireframe (`HologramFraming.ReferenceWidth`). VECTOR se ve más estrecho (unos 372 px) y se centra con la caja de su manifiesto. Esferas: VECTOR 9,07, BLADE 9,38, HAMMER 8,40; la prueba exige ≤ 10 m (`MaxSphereDiameter`).
- Comprobado con una sonda, del menú a SELECT SHIP sin pulsar START (para no tocar `settings.json`): VECTOR 3D girando, BLADE y HAMMER wireframe, vuelta a VECTOR 3D y `v0.14.7` en el menú.

## Casco 3D de BLADE: etapa 1, Blender

(spec `docs/cascos-3d-2-blade.md` v1.0, rama `feature/hull-3d-blade`; la versión sube a 0.14.8 en la etapa 4): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador no cambia nada: el juego aún no usa el modelo (BLADE sigue con su casco wireframe).

- `art/blender/hull_blade.py` traduce `buildHull()` con `VAR = 3` (ASALTO) y `LIV = true` de `designs/casco-3d-blade.html`, con la geometría de las marcas (los dibujos los pondrá Godot). Las variantes 1 FURTIVO y 2 NAVAL se quedan como diseño. **El script es la fuente**: el `.blend` se regenera.
- Lo nuevo de `lib/`: `hull_blade_geometry.py` (fuselaje de BLADE con sección de lente p = 1,2, `skin_grid`, `skin_ribbon`, cúpula burbuja, carenado, puntas traseras y base de las placas) y `textures_hull_blade.py` (`camo_set`, `camo_mask`, `hull_hazard_set`, `hull_antislip_set`; el prefijo `hull_` los separa de los de la cabina de BLADE, que son otro algoritmo). Panza y metales con `paint_set` y `brushed_set` de VECTOR. `hull_geometry.extrude` gana `capped_bevel` (tope de inglete √2 de three.js, sin él la punta trasera salía 1,6 cm más larga); VECTOR no lo usa, así que su deriva no cambia aunque en una esquina se aparta unos milímetros de su prototipo.
- Salida en `assets/ships/`: `hull_blade.glb` (6,1 MB, 28.872 triángulos sin marcas y 29.416 con ellas; el prototipo da ~30.300 / 30.900 porque cuenta los triángulos de tamaño cero que aquí se quitan), `hull_blade.manifest.json` y las máscaras `hull_blade_camo_mask.png` / `hull_blade_armor_mask.png`. Quemaduras: las de VECTOR. Godot saca 21 texturas como `hull_blade_T_*.png`. Medidas: z −5,20 → 3,608 (8,808 m), sonda a −5,75, semiancho **1,612**, y −0,234 → 0,519; esfera con sonda **9,927 m**.
- **El camuflaje es una máscara**: R = tono (0 base, 128 claro, 255 oscuro), G = desconchón, B = grano ((k − 0,9) / 0,2). En el `.glb`, `M_Paint` y `M_PaintArmor` llevan la máscara como color; Godot pondrá el de la pintura (en la etapa 3, con las máscaras sueltas y filtro más cercano, porque la compresión del `.glb` rompería los bordes duros). En las capturas y el `.blend`, BOSQUE ya coloreado.
- Manifiesto con el formato del de VECTOR (`bounds` = sin marcas y con sonda, la que usa el holograma; `boundsWithLivery` con marcas; `livery` = el grupo `Markings`) y además `tips`, `armor`, `bottom`, `navLights`, `strobes`, `flickerLights` (las 9 que titilan), `probe`, `camoMasks` y `repeats` (la punta pasa de `M_Hazard` ×3 a `M_Paint` ×0,35 sin marcas: Godot tendrá que cambiar la escala de las UV). La anticolisión se exporta apagada (intensidad 0).
- **Decisión del usuario, cambia el prototipo y la spec**: la placa de blindaje 0 pasa de z −3,4 a **−2,95**, porque tapaba la mitad trasera del número del morro (también en el prototipo).
- Comprobado: las 8 texturas idénticas byte a byte al prototipo (ejecutando su código con Node) y la máscara reconstruye el color a ±1; medidas de la sección 3.3 y los cinco vacíos dentro de su margen (el script falla si no, o si falta una pieza del contrato); dos ejecuciones dan el mismo `.glb`; el `.glb` de VECTOR no cambia. Calcomanías con la textura de prueba derechas y sin espejo. Comparado con el prototipo en el navegador del panel (abre como `file://`).
- Se aparta de la spec o la concreta, para las etapas siguientes: pinturas con **F5** (la spec dice F6, que son las naves de prueba); **sin llamas ni achatado de la boca** (no hay efectos de velocidad; decisión de VECTOR), solo los vacíos; el número `B-02` **opaco**, como el prototipo (la spec dice 90 %); Black Ops One no está en el proyecto y hay que bajarla en la etapa 3 (OFL). La bola de sensores no toca la pista: la nave flota a 2 m.

## Casco 3D de BLADE: etapa 2, el casco en carrera

(spec `docs/cascos-3d-2-blade.md` v1.0, rama `feature/hull-3d-blade`; la versión sube a 0.14.8 en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: BLADE lleva el casco 3D ASALTO (BOSQUE con marcas) en la cámara exterior; en cabina no se dibuja. HAMMER, el fantasma, las naves de prueba y el menú siguen con su wireframe. Sustituye a lo que las secciones anteriores dicen del semiancho de BLADE (1,6 m): el de colisión es **1,61 m**; el wireframe sigue llegando a 1,6.

- **`ShipHull3D` ya no sabe de VECTOR**: las piezas, los vacíos y las luces que titilan salen del contrato del estilo de su perfil (`HullContract.For`); la iridiscencia (cúpula de VECTOR, bola de sensores de BLADE, 0,18 × el factor del manifiesto) y el color de cada luz, del manifiesto. La pintura de VECTOR sigue igual; la de BLADE va aparte. VECTOR sale **idéntico al píxel** al commit de la etapa 1 (cinco capturas con `--fixed-fps 60`: parrilla, exterior, cabina y orbital).
- **Se aparta de la spec**: el camuflaje no es un shader. El color se hornea una vez en la CPU desde la máscara sin pérdidas (`hull_blade_camo_mask.png`, `MilitaryHullPaint.BakeCamo`) en una textura con mipmaps, compartida por las instancias con la misma pintura: mismo píxel que el prototipo (±1) y sin centelleo de lejos. Así el material sigue siendo `StandardMaterial3D` y las quemaduras irán con el detalle, como en VECTOR. Panza del color de `botOf` con rugosidad fija 0,65 (la textura × 2,6 del prototipo no cabe en Godot).
- **Decisión del usuario, cambia el prototipo y la spec**: suelo de la cabina (`Canopy_Floor`, `M_CanopyFloor`), con la planta de la cúpula, 1,5 mm sobre la piel y sobre el arranque del carenado, sin pasar de 1 mm bajo el cristal, siempre del **tono base de la pintura, liso**: el camuflaje no se ve a través del cristal. El contrato pasa a 40 piezas y el casco a 32.148 / 32.692 triángulos.
- Brillo de levitación de 3 × 9 m centrado 0,7 m por delante (`HoverGlowShape` en el perfil). Importación del `.glb` sin LOD ni luz horneada, como VECTOR. Sin llamas ni estelas (no hay efectos de velocidad).
- **El holograma de SELECT SHIP ya enseña el casco 3D de BLADE**, porque usa el mismo código: sus pruebas pasan a 227,6 px de ancho y esfera de 9,93 m con la sonda. No se ha mirado en el menú. La etapa 4 queda casi en comprobarlo y subir la versión.
- Todavía no: F5 recorre las pinturas de VECTOR y en BLADE no cambia nada (el panel enseña esos nombres); las calcomanías no se ven (falta Black Ops One); la anticolisión está apagada. El daño visible usa el código común y debería funcionar en RACE, sin probar. Todo eso, en la etapa 3.
- Equilibrio en `circuit_01` sin boost: BLADE 40,333 por vuelta antes y después; total de 3 vueltas +0,017 s. Reglas 1 y 2 en ✓. Rendimiento sin medir.
- Para pruebas automáticas: una ventana del juego puede recibir teclas de fuera mientras se abre (salió una captura con la pausa abierta); la sonda imprime `GetTree().Paused` para detectarlo.

## Casco 3D de BLADE: etapa 3, pinturas, marcas, luces y daño

(spec `docs/cascos-3d-2-blade.md` v1.0, rama `feature/hull-3d-blade`; la versión sube a 0.14.8 en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que la etapa 2 dice de que F5 no cambia BLADE, de las calcomanías invisibles y de la anticolisión apagada.

- Catálogo (`MilitaryPaintCatalog`): las 20 pinturas del prototipo (10 camuflajes y 10 lisas; NEGRO OPERACIONES y GRIS NAVAL en SATINADO, el resto MATE), primero las 20 sin marcas y luego las 20 con marcas; por defecto BOSQUE con marcas (la 21). No se elige en ningún menú ni se guarda.
- **F5 / Mayúsculas + F5 recorren las 40 de la nave que se conduce**: cada estilo de casco guarda su combinación (`HullPaints`, índices; `Player.SetHullPaint(estilo, índice)`), que dura hasta cerrar el juego, también con F10 y RESTART. El panel enseña `PAINT BOSQUE · MARCAS · 21/40 · F5`, y `PAINT —` en HAMMER.
- Con marcas se ven `B-02` (Black Ops One de 230 px, **opaco** como el prototipo) y el distintivo inventado, en `#141612` sobre las pinturas claras y `#DEDECE` sobre las oscuras, y las puntas llevan las franjas de aviso; sin marcas, ni calcomanías y las puntas con la pintura. Cada punta tiene una copia de la pintura con `Uv1Scale` = repetición de la pintura / la de las franjas (0,35 / 3), porque sus UV vienen horneadas para las franjas.
- **Black Ops One** (`assets/fonts/BlackOpsOne-Regular.ttf`, 163 KB, con `BlackOpsOne-OFL.txt`), bajada con el permiso del usuario del repositorio de Google Fonts.
- Anticolisión: 9 de intensidad durante 0,06 s cada 1,2 s, la de abajo 0,6 s después; con el tiempo de la nave, así la pausa la congela; no titila con el daño; el holograma no la mueve. Periodo, duración, desfase e intensidad en el grupo **Casco 3D** del `Player` (`HullStrobe*`).
- Daño: el de VECTOR, con las 9 luces del contrato de BLADE, el humo desde `Smoke` y las quemaduras con el detalle de Godot por la UV2, también en el camuflaje y en las puntas pintadas. **Se aparta de la spec**: lo quemado solo se oscurece, no se vuelve mate.
- Comprobado con sondas: seis pinturas (BOSQUE, DESIERTO, ÁRTICO y NEGRO OPERACIONES con marcas; NEGRO OPERACIONES y BOSQUE sin ellas), puntas con y sin franjas, y RACE con daño 3 (quemaduras y humo). VECTOR idéntico al píxel al commit de la etapa 2, también con GRAFITO con librea. La anticolisión solo en tests: en las capturas no se ve destellar.
- No entra: intensidades de las luces de posición, cola, formación y toberas en el Inspector (salen del manifiesto), y el × 1,6 de las toberas con boost (VECTOR tampoco lo tiene).

## Casco 3D de BLADE: etapa 4, holograma

(spec `docs/cascos-3d-2-blade.md` v1.0, rama `feature/hull-3d-blade`, versión **0.14.8**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen de que BLADE sigue con su holograma wireframe y de su esfera de 9,38 m.

- SELECT SHIP enseña el casco 3D de BLADE con BOSQUE con marcas (`B-02` y distintivos legibles): el mismo `ShipHull3D` que en carrera, con las luces fijas en el mundo del menú y los reflejos del holograma de VECTOR, sin daño, humo, brillo de levitación ni anticolisión (el menú no llama a `UpdateEffects`, así que las luces se quedan con la intensidad 0 del modelo). No hizo falta código nuevo: ya lo enseñaba desde la etapa 2.
- Escala fija de siempre: BLADE a 227,6 px de ancho y esfera de **9,93 m con la sonda** (sin ella, 9,41), por debajo de los 10 m de `MaxSphereDiameter`. HAMMER sigue con su holograma wireframe hasta su spec.
- Comprobado con una sonda, del menú a SELECT SHIP sin pulsar START (`settings.json` sin cambios): BLADE 3D girando, VECTOR 3D, HAMMER wireframe, vuelta a BLADE 3D y `v0.14.8` en el menú. Arrastre e inercia, sin cambios y sin probar en esta etapa.

## Casco 3D de HAMMER: etapa 1, Blender

(spec `docs/cascos-3d-3-hammer.md` v1.0, rama `feature/hull-3d-hammer`; la versión sube a 0.14.9 en la etapa 4): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador no cambia nada: el juego aún no usa el modelo (HAMMER sigue con su casco wireframe).

- `art/blender/hull_hammer.py` traduce `buildHull()` con `VAR = 1` (MINERO) y `LIV = true` de `designs/casco-3d-hammer.html`, con la geometría de las marcas (los dibujos los pondrá Godot). Las variantes 2 REMOLCADOR, 3 DEMOLICIÓN y 4 FUNDICIÓN se quedan como diseño. **El script es la fuente**: el `.blend` se regenera. `docs/casco-3d-hammer.html` es una copia exacta del prototipo.
- Lo nuevo de `lib/`, sin tocar nada de lo que ya había: `hull_hammer_geometry.py` (fuselaje en superelipse n = 3,2 con cara roma, piel, canard facetado, `slab`, `profile_extrude`, `poly_tube`, `beam`, `rbox`, `cyl`) y `textures_hull_hammer.py` (la pintura como máscara). Chapa oscura, acero, chapa lagrimada y franjas son los de la cabina de HAMMER (`textures_industrial`, semillas 82–85); titanio y cobre, el `brushed_set` de VECTOR (32 y 33). Quemaduras: las de VECTOR.
- **La pintura es una máscara**: `color = pintura × MUL × 1,25 + ADD`, con `hull_hammer_body_mul/add.png` (semilla 87: casco, canard, puntas caídas, aletas y compartimento) y `hull_hammer_cab_mul/add.png` (semilla 89: cabina). Los ruidos de `plate_layers` repiten las llamadas de `plate_set` sin tocarlo. En el `.glb`, los `M_Paint*` y `M_PaintCab` llevan MUL como color; en las capturas y el `.blend`, AMARILLO OBRA ya coloreado.
- Salida en `assets/ships/`: `hull_hammer.glb` (6,5 MB, 83 mallas; 66.538 triángulos sin marcas y 66.648 con ellas: la spec da ~1.360 más porque el prototipo cuenta sus llamas y estelas), `hull_hammer.manifest.json` y las cuatro máscaras. Medidas: z −3,829 → 3,00 (6,83 m), semiancho **2,502**, y −0,52 → 1,353 (1,604 sin los extras del techo), esfera **8,67 m**, iguales a las del prototipo.
- Manifiesto con el formato del de BLADE y además `paintedBody`, `paintedCab`, `paintMasks`, `leadingEdges` (con marcas `M_Hazard`; sin ellas `M_PlateDark` con escala de UV 0,4167, porque sus UV vienen horneadas para las franjas), `amberLights`, `tailLights`, `workLights`, `beacons` (lentes de las balizas del techo, apagadas a 0,05), `flickerLights` (las 12 que titilan), `livery` (13 piezas que solo se ven con marcas: las calcomanías, `Fin_*_Hazard` y `EngineBay_Hazard`) y `boundsWithoutRoofExtras`. Balizas y focos son grupos (`Beacon_*`, `Work_*`) dentro de `Cab`.
- **Se aparta de la spec**: las piezas extruidas llevan las UV del prototipo (las de `ExtrudeGeometry`), no `boxUV`, para que la chapa quede igual. Jaulas de las balizas y abrazaderas de las tuberías sin sombra, como en el prototipo. **Sin llamas ni achatado de la boca** (decisión de VECTOR), solo los vacíos. Para las etapas siguientes: pinturas con **F5** (la spec dice F6, que son las naves de prueba).
- Comprobado: las 8 texturas idénticas byte a byte al prototipo (todos los píxeles, ejecutando su código con Node); MUL y ADD iguales a ±7·10⁻⁶ y el color reconstruido de las máscaras de 8 bits a ±1 con AMARILLO OBRA y BLANCO FLOTA; medidas de la sección 3.3 y los cinco vacíos dentro de su margen (el script falla si no, o si falta una pieza del contrato); dos ejecuciones dan el mismo `.glb`. Calcomanías con la textura de prueba derechas y sin espejo. Comparado con el prototipo en el navegador del panel (abre como `file://`).
- Inventario para la etapa 2: `ShipHull3D` tiene ramas por estilo (`Racing`, `Military`); HAMMER necesita un tercer estilo con su aplicador, y se propone hornear el color de las máscaras en la CPU, como el camuflaje de BLADE. Los efectos de velocidad no existen, así que el color de la llama por nave no se puede aplicar. Los patines (y −0,52) no tocan la pista: la nave flota a 2 m. Ancho de colisión: sigue en 2,50 m.

## Casco 3D de HAMMER: etapa 2, el casco en carrera

(spec `docs/cascos-3d-3-hammer.md` v1.0, rama `feature/hull-3d-hammer`; la versión sube a 0.14.9 en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Cambio visual buscado: HAMMER lleva el casco 3D MINERO (AMARILLO OBRA con marcas) en la cámara exterior; en cabina no se dibuja. Ya las tres naves llevan casco 3D en carrera; el fantasma, las naves de prueba y el menú siguen con su wireframe. Sustituye a lo que las secciones anteriores dicen de que HAMMER no tiene casco 3D.

- Estilo nuevo `HullStyle.Industrial` y su contrato en `IndustrialHull.cs` (`IndustrialHullPieces`: 45 piezas, 12 luces que titilan; ni las balizas del techo ni las toberas). `HullContract.For` y `HullPaints` ya distinguen los tres estilos. `HullManifest` lee lo nuevo de HAMMER (`PaintedBody`, `PaintedCab`, `LeadingEdges`, `Beacons`, `PaintMasks`, `BoundsWithoutRoofExtras`…).
- **Pintura**: `ShipHull3D` hornea una vez en la CPU el color del casco y el de la cabina desde sus máscaras (`IndustrialHullPaint.Bake`: pintura × MUL × 1,25 + ADD, redondeo a par) en una textura con mipmaps, compartida por las instancias con la misma pintura, como el camuflaje de BLADE. Rugosidad y normal, las del modelo. Por ahora, AMARILLO OBRA en casco y cabina; F5 tiene una sola pintura en HAMMER (`PAINT AMARILLO OBRA · MARCAS · 1/1`) hasta la etapa 3. Las calcomanías quedan invisibles hasta que se dibujen (etapa 3); las franjas de aletas, compartimento y borde del canard sí se ven.
- Perfil: panorama de BLADE, brillo de levitación de 3,4 × 7,4 m centrado en z −0,5, ancho de colisión **2,50 m** (el manifiesto da 2,502, al centímetro igual que el wireframe) y factor de cámara 0,92 sin cambios. Importación del `.glb` sin LOD ni luz horneada; Godot saca 24 texturas como `hull_hammer_T_*.png`. Sin llamas ni estelas (no hay efectos de velocidad), y por tanto sin color de llama por nave.
- **El holograma de SELECT SHIP ya enseña el casco 3D de HAMMER**, porque usa el mismo código: sus pruebas pasan a 353,2 px de ancho y esfera de 8,67 m. No se ha mirado en el menú: la etapa 4 queda casi en comprobarlo y subir la versión.
- Comprobado con sondas: parrilla, órbita F4, conduciendo con el piloto y en cabina (oculto con el código común). Rendimiento en cámara exterior conduciendo, 10 s por nave en la misma ejecución, a 144 Hz: 144 FPS y ningún frame lento en las tres (peor frame ~10 ms); sin vsync, 1,39 ms de media HAMMER, 1,35 BLADE y 1,27 VECTOR. No se ha probado en un PC flojo. VECTOR y BLADE no se han comparado al píxel: sus ramas del código no cambian.
- Equilibrio en `circuit_01` sin boost, igual que antes: BLADE −0,117, VECTOR 40,450, HAMMER +0,333. Reglas 1 y 2 en ✓.

## Casco 3D de HAMMER: etapa 3, pinturas, marcas, balizas y daño

(spec `docs/cascos-3d-3-hammer.md` v1.0, rama `feature/hull-3d-hammer`; la versión sube a 0.14.9 en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que la etapa 2 dice de que F5 tiene una sola pintura en HAMMER y de las calcomanías invisibles.

- Catálogo (`IndustrialPaintCatalog`): las 20 pinturas del prototipo (15 lisas y 5 bicolor, con la cabina de otro color; todas con el mismo acabado), primero las 20 sin marcas y luego las 20 con marcas; por defecto AMARILLO OBRA con marcas (la 21). F5 / Mayúsculas + F5 las recorren (`PAINT NARANJA · CABINA BLANCA · MARCAS · 37/40 · F5`). No se elige en ningún menú ni se guarda.
- `IndustrialHullLook`: casco, cabina (`cabOf`), marcas y su color (`#141412` si R + G + B del casco > 360, si no `#E8E2D0`: oscuras en AMARILLO VIVO, BLANCO FLOTA, CREMA y BLANCO · CABINA ROJA). Con marcas se ven las 10 calcomanías y las franjas de aletas y compartimento, y el borde del canard lleva franjas; sin ellas, nada de eso y el borde con una copia de `M_PlateDark` con `Uv1Scale` 0,4167 (sus UV van horneadas para las franjas), como las puntas de BLADE.
- Calcomanías (`IndustrialDecalDrawing`: `03`, logotipo M·7 inventado, NO STEP, HOT y `HMR-03`), con el dibujo y las medidas del prototipo. **El pintor de calcomanías gana tres cosas**: `DecalShape.Outline` (polilínea cerrada con grosor; con `Radius` > 0, esquinas redondeadas con un círculo en cada vértice), `DecalAlign.Left` y `Erase` (el `!` vaciado del triángulo: va en un nodo aparte con `CanvasItemMaterial` en resta, que quita también el alfa), más `DecalFont.ShareTech` con `Bold` (`VariationEmbolden` 0,6). Los lienzos de VECTOR y BLADE no usan nada de eso y se pintan en un solo nodo como antes.
- Balizas del techo (`IndustrialHullBeacons`, `ShipHull3D.SetBeacons`): **la lógica de la cabina 3D de HAMMER** (`IndustrialLamps`) con el parpadeo a 2 Hz sacado del tiempo de la nave, así la pausa las congela; ámbar 4 ± 1,5 × sen(20 t) con el boost, roja 5 con daño 2 y parpadeando con daño 3, 0,05 apagadas y en TIME TRIAL; no titilan con el daño. **Se aparta de la spec**: sin grupo propio en **Casco 3D**; comparten los ajustes del grupo **Cabina 3D: HAMMER** (`Player.BuildIndustrialLampSettings`).
- Daño: el común (quemaduras con el detalle por la UV2, también en el borde pintado del canard; humo desde `Smoke`, en la boca del escape vertical; parpadeo de las 12 luces). Como en BLADE, lo quemado se oscurece pero no se vuelve mate. Brillo de levitación, el común con el tamaño del perfil.
- Comprobado con sondas (una C# temporal para el boost y el daño): cuatro pinturas, las cinco calcomanías leídas de su textura (con el `!` vaciado), balizas con boost (4,4–5,5), daño 2 (5) y daño 3 (5 / 0,05) y daño 3 con quemaduras y humo. Sin comprobar en imagen: el parpadeo de las luces, el brillo al saltar una cresta, la pausa con humo y balizas y que el humo salga justo de la boca del escape (la nave se movía).

## Casco 3D de HAMMER: etapa 4, holograma

(spec `docs/cascos-3d-3-hammer.md` v1.0, rama `feature/hull-3d-hammer`, versión **0.14.9**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec y los cascos 3D: **las tres naves llevan casco 3D en carrera y en el selector**. Sustituye a lo que las secciones anteriores dicen de que HAMMER sigue con su holograma wireframe y de su esfera de 8,40 m.

- SELECT SHIP enseña el casco 3D de HAMMER con AMARILLO OBRA con marcas: el mismo `ShipHull3D` que en carrera, con las luces fijas en el mundo del menú y los reflejos de los otros dos, sin daño, humo ni brillo de levitación; las balizas del techo se quedan apagadas (0,05 del modelo), porque el menú no llama a `SetBeacons`. No hizo falta código nuevo: ya lo enseñaba desde la etapa 2.
- Escala fija de siempre: HAMMER a 353,2 px de ancho y esfera de **8,67 m** (BLADE 9,93 con la sonda, VECTOR 9,07), por debajo de los 10 m de `MaxSphereDiameter`. Ninguna nave enseña ya el wireframe en el selector; el wireframe sigue para el fantasma, las naves de prueba y el fondo del menú.
- Comprobado con una sonda, del menú a SELECT SHIP sin pulsar START (`settings.json` sin cambios): HAMMER, BLADE y VECTOR en 3D, vuelta a HAMMER y `v0.14.9`. Arrastre e inercia, sin cambios y sin probar en esta etapa.
- Para una sonda del menú con `--script`: la escena principal no se carga sola; hay que abrir `res://scenes/MainMenu.tscn` con `change_scene_to_file`.

## Selector de pinturas: etapa 1, pintura guardada

(spec `docs/selector-pinturas.md` v1.0, rama `feature/paint-select`; la versión sube a **0.15.0**, minor por decisión del usuario, en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Para el jugador no cambia nada hasta que haya una pintura guardada: aún no hay pantalla PAINT.

- Las 60 pinturas y los acabados ganan `ScreenName` en inglés (tablas de la spec, 3.4); `Name` sigue siendo el interno. `DisplayName` (panel F9) ya va en inglés: `GRAPHITE #07`, `WOODLAND · MARKINGS`, `ORANGE · WHITE CAB · MARKINGS`.
- `settings.json` gana `shipPaints` (`{ "ship_01": { "paint": "racing_red", "marks": true } }`), sin subir la versión de formato. Nave desconocida, pintura de otro catálogo o valores raros se ignoran sin dar el archivo por corrupto; `marks` ausente o no booleano = el de la pintura por defecto. Sin entradas, el campo no se escribe. RESET RECORDS no lo toca.
- `Main` lee los ajustes en los dos modos (antes solo en TIME TRIAL, en `SetupGhost`) y monta la nave con la pintura guardada de las tres naves, así F10 enseña la de la nave nueva. **F5 manda sobre la guardada** mientras dure el juego (decisión del usuario) y nunca guarda; el panel parte de la que lleva la nave. SELECT SHIP lee las pinturas cada vez que se abre.
- Las specs de los cascos dicen que las pinturas por defecto están en el Inspector: no lo están, salen de los catálogos. La spec dice `design/` (es `designs/`).
- Comprobado con sondas (archivos del usuario apartados y devueltos): VECTOR con RACING RED y librea en el holograma y en la parrilla, HAMMER con una pintura inexistente sale con la de por defecto sin avisos, BLADE con la suya.

## Selector de pinturas: etapa 2, pantalla PAINT

(spec `docs/selector-pinturas.md` v1.0, rama `feature/paint-select`, versión **0.15.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. El jugador elige la pintura de cada nave entre sus 40 combinaciones.

- SELECT SHIP: START, PAINT y BACK (PAINT desactivada con una COMING SOON). PAINT abre la pantalla encima con el mismo holograma y el mismo giro, sin rehacerlo; cada muestra pinta la nave al momento. APPLY guarda y BACK / ESC vuelve sin cambios; las dos vuelven con PAINT seleccionada y la pintura guardada. M (acción `menu_marks`) cambia lisa ↔ con marcas.
- Composición TALLER. **Se apartan de la spec, validado**: el pie empieza en x = 196 (la spec dice 110 porque en la maqueta la versión va en x = 28; en el juego va en x = 100) con el espaciado de la maqueta (0,08 em) y se reduce si no cabe; APPLY / BACK no se marcan mientras la selección está en las muestras (`OptionList.ShowSelection`; la maqueta marca APPLY siempre); el nombre de la pintura en Orbitron Medium (la spec), aunque la maqueta lo pone en 700. Nuevo color `Palette.PaintName` (`#E9F6FF`, de la spec) y colores `Paint*` de las muestras y la etiqueta; los de dentro de las muestras son de los catálogos.
- El nombre de la pintura toma un tamaño por nave (el más largo con la etiqueta más ancha cabe en el ancho de las cuadrículas, que sobresalen 6 px del contenido del panel, como en la maqueta); la cabecera se reduce si no cabe antes del panel.
- **Tirones**: repintar costaba hasta 30 ms la primera vez. Ahora las máscaras de BLADE y HAMMER se leen una vez, sus colores se calculan en otro hilo al abrir PAINT (y ya en RGBA8) y las calcomanías se guardan por contenido y se empiezan como mucho 2 por frame. Medido a 144 Hz con 40 cambios en 80 frames: ningún frame de más de 16,7 ms en las tres naves; el peor, ~16 ms (un refresco perdido) al ver una librea nueva. **Se probó leer las calcomanías con `TextureGetDataAsync`**: menos espera, pero HAMMER salía con 62 píxeles distintos sin causa clara; se descartó. Una `GetImage` síncrona dentro de su llamada perdió el dispositivo de D3D12 (`0x887a0005`). No se ha probado en un PC flojo.
- Comprobado: carrera en TIME TRIAL con las tres naves idéntica al píxel al commit de la etapa 1 (con `--fixed-fps 60`).
- **Para medir**: un `GD.Print` en cada repintado costaba más que el repintado (la consola de Windows es lenta) y falseaba los tirones; no medir con prints dentro de lo que se mide.

## Rivales: etapa 1, parrilla llena

(spec `docs/rivales-1-parrilla.md` v1.0, rama `feature/rivals-grid`; la versión sube a 0.16.0 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. En RACE, 7 rivales ocupan las marcas libres, cada uno con una nave y una pintura al azar (cambian con RESTART); se ven desde la cabina y desde fuera, salen en el radar y el minimapa y **se quedan quietos** también tras el GO (conducir es la etapa 2). En TIME TRIAL no hay rivales. Sustituye a lo que las secciones anteriores dicen del ojo de las cabinas.

- Se aparta de la spec: el piloto es **F7** (la spec dice F8) y las naves de prueba **F6** (dice F7). Sin efectos de velocidad, los rivales no llevan toberas ni estela: las únicas luces de boost por fuera son las balizas de HAMMER.
- Inventario: no hizo falta sacar nada de `Player`; la nave de la IA se monta con las piezas puras (`ShipPhysics`, `ShipAttitude`, `RaceTracker.Advance`), como `ShipSimulator`. Piloto de una nave en `circuit_01`: ~90 ms (trazada ~28, calibración ~60), sin caché en disco. La carga de la carrera tarda ~200 ms más con los 7 rivales (primer frame a ~650 ms frente a ~465). Los cascos no se pisan en la parrilla (20 m entre columnas, 16 m entre puestos del mismo lado).
- **Luces**: cada casco llevaba tres direccionales en la misma capa; con 8 naves serían 24 (Godot tiene un tope) y todas se iluminarían entre sí. Los rivales van en `ShipHull3D.RivalLayer` (capa 12) sin luces propias, con un solo `HullLightRig` colgado del cuerpo del `Player`: gira con tu nave y no se apaga en cabina. Comprobado: TIME TRIAL idéntico al píxel al commit anterior.
- **Decisión del usuario, ojo de las cabinas dentro del casco 3D**: los rivales se veían muy por encima desde la cabina, porque el ojo iba por debajo de la propia nave. Ahora, desde la pista: VECTOR **2,55 m** (`Eye.Y` 0,55; antes 1,45), BLADE **2,42 m** (0,42; antes 0,90) y HAMMER **2,87 m** (0,87; antes 2,03), dentro de su cúpula o cabina (VECTOR 2,38–2,71, BLADE 2,20–2,50, ventanas de HAMMER 2,76–2,98). FOV, inclinación y profundidad no cambian. Se ve más pista bajo el horizonte; desde las primeras filas el semáforo puede salirse por arriba (sobre todo HAMMER).
- Para medir dónde está una pieza de un casco 3D: un `--script` que instancia el `.glb` y suma las `AABB` globales; ojo, en esas cajas la Y del juego sale como −Z.
- Para pruebas automáticas con otro modo o nave: una clase C# temporal en `scripts/` que cambia `GameSession` en su **constructor** (en `_Ready`, instanciada desde `_initialize`, no llega a correr), creada con `load(...).new()`.

## Rivales: etapa 2, rivales en carrera

(spec `docs/rivales-1-parrilla.md` v1.0, rama `feature/rivals-grid`, versión **0.16.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que la etapa 1 dice de que los rivales se quedan quietos.

- En el GO, los 7 rivales conducen con el piloto de su nave (trazada y calibración de `PilotCache`, sin derrapar), dan las 3 vueltas con su propio `RaceTracker` y, al terminar, cortan el boost y siguen al 60 % de su objetivo. Cuando terminas tú, los demás siguen corriendo detrás de los resultados. No guardan récords.
- Mismas reglas que el jugador: física (`Player.BuildPhysicsSettings`), daño (grupo **Daños** de `Main`), recolocación, destello en la barrera (ya uno por nave) y boost (cargas desde el GO, una por vuelta al entrar en la recta más larga; en `circuit_01` empieza a 3533 m, casi en la meta). La sacudida es solo tuya. La pausa los congela; F7 sigue siendo solo para tu nave.
- Ritmo: un solo margen para todos (`RivalPace` 0,97 y `RivalCooldownPace` 0,6 en el grupo **Rivales** de `Main`; PACE en F9). Con 0,97, BLADE da vueltas de 40,32 s y HAMMER de 40,75 s en `circuit_01`, como el simulador de equilibrio, sin tocar la barrera.
- Medido a 144 Hz, 10 s desde el GO con todos juntos: ningún frame lento; peor frame 8,3 ms en exterior y 14,3 ms en cabina. La carga sube de ~0,43 s a ~0,83 s (los pilotos de las tres naves, ~0,36 s, ya en paralelo). TIME TRIAL idéntico al píxel al commit de la etapa 1.
- Sin comprobar en el juego: un rival chocando (destello, daño y humo) y el deslizador PACE en movimiento.
- **Pendiente, decisión del usuario**: los rivales con la misma nave van en fila, solapados (puestos a 8 m y naves de 7–9 m, misma línea y mismo ritmo). Se propuso ritmo por rival (± 2 % sorteado) y carril propio en las rectas (−4…+4 m lejos de las curvas); el usuario prefiere compararlo con lo que proponga la spec 3 de rivales antes de tocar nada.

## Rivales 2: etapa 1, pilotos y clasificación en directo

(spec `docs/rivales-2-clasificacion.md` v1.0, rama `feature/rivals-2-grid-classification` —la spec dice `feature/rivals-standings`—; la versión sube a 0.17.0 en la última etapa): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que las secciones anteriores dicen de `POSITION 1/8` en el HUD y del minimapa arriba a la izquierda.

- Cada rival lleva un piloto de los 20 (`PilotCatalog`), 7 distintos por carrera, sorteados después de naves y pinturas (con la misma semilla, la misma alineación de antes más los pilotos). El jugador es `PLAYER`. F9 y la consola enseñan el apodo.
- `Main` monta `RaceStandings` en RACE y cada frame le pasa el jugador (id 0, su marca) y los rivales (su número), desde sus `RaceTracker` y su distancia sobre el eje; los intervalos se refrescan cada 0,25 s. Las naves de prueba y el fantasma no entran. La posición de los resultados sigue siendo 1 hasta la etapa 2.
- Panel (diseño `designs/clasificacion-hud.html`, B · PANEL): cinco huecos con el jugador en el del medio, en Share Tech Mono con las medidas de la página; también en cabina, **fijo en pantalla** (decisión del usuario: en cabina se ven panel, vuelta y cronómetro; nada del HUD se inclina). Colores nuevos `Palette.StandingsName` y `StandingsPlayerStrip`. La línea de la izquierda llega al 80 % en el medio, como la página.
- Minimapa: radio 56 (`MinimapDiameter` 112), arriba a la derecha, centrado con la línea más ancha posible de LAP / tiempo / BEST (calculada una vez) y `MinimapGap` 32 px bajo la línea de base de BEST; igual en TIME TRIAL. El tiempo de sector queda encima sin tocarlo (unos 13 px por cálculo).
- Parámetros en los grupos **Clasificación** y **Minimapa** de `Main`. Los 5 huecos son una constante.
- Comprobado con capturas: parrilla, en marcha (8º con los huecos de abajo vacíos), cabina de VECTOR y TIME TRIAL. Sin comprobar por el agente: ir 1º, adelantar y las cabinas de BLADE y HAMMER (las validó el usuario jugando).

## Rivales 2: etapa 2, clasificación final

(spec `docs/rivales-2-clasificacion.md` v1.0, rama `feature/rivals-2-grid-classification`; la versión sube a 0.17.0 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que las secciones anteriores dicen de que `FinalPosition` es siempre 1 en los resultados.

- Al llegar el jugador, `RaceStandings` fija el orden de pista de ese momento (también el del panel) y da a cada rival sin terminar un tiempo estimado: tiempo ahora + lo que le falta / su velocidad media en la última vuelta (sin ninguna, desde el GO; con ritmo nulo, 1 m/s). Si una estimación queda igual o por debajo de la de delante, pasa a esa + 0,001 s. Las llegadas siguientes pasan la fila a real sin moverla; si contradicen el orden, manda el orden y la consola avisa.
- `RaceResult.Classification`: los participantes con puesto, piloto, nave, tiempo, estimado o real y mejor vuelta, y la diferencia con el primero (`GapToLeader`). La clasificación sigue cambiando con los resultados ya en pantalla. `Main` la añade al enseñar los resultados (`WithClassification`): la franja enseña el puesto real. `RaceTracker.FinalPosition` sigue valiendo 1 (no conoce a los demás). Los récords no cambian.
- Consola: la tabla `[Race] Classification (N estimated)` al llegar el jugador y con cada llegada de un rival. Sin nada en F9.
- Arreglo que ya venía de antes: elegir una opción de los resultados con el teclado cambiaba de escena en medio del `_Process` de `Main`, y la rejilla daba dos errores fuera del árbol; ahora ese frame se corta ahí.
- Comprobado con el piloto, carreras completas con `--fixed-fps 60`: estimados 2:05.676 / 2:05.806 y reales 2:05.667 / 2:05.783; franja `7th / 8` igual que el panel; BACK TO MAIN MENU nada más salir, sin errores. Sin comprobar por el agente: la pausa en los resultados y una llegada fuera de orden en el juego (sí en tests).

## Rivales 2: etapa 3, clasificación en resultados

(spec `docs/rivales-2-clasificacion.md` v1.0, sección 7.1, rama `feature/rivals-2-grid-classification`, versión **0.17.0**): hecha y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen de la franja de resultados de 340 px con las opciones en la tercera columna y de que las llegadas tras el jugador no cambian de puesto.

- Maqueta `designs/clasificacion-resultados.html`, versión **B · TABLA A LA DERECHA**, con tiempos totales y la etiqueta `EST` (elegidos por el usuario). Franja de 440 px (`ResultsBandHeight`); resultado y tiempos como antes; la tabla en x = 890; separadores en x = 470 y 860, centrados en la parte de arriba; opciones en fila (`OptionList.Horizontal`), a 22 px (`ResultsOptionFontSize`), con ↑ ↓ y ← →.
- **Decisión del usuario, cambia la 4.3 de la spec**: tras tu llegada, los rivales que llegan después se reordenan por su tiempo real (las llegadas delante de los que siguen en pista); tu puesto y el de los llegados antes que tú no se mueven. Con los rivales en grupo, 4 de 7 llegadas contradecían el orden fijado y la tabla salía con tiempos desordenados. La consola avisa cuando una llegada cambia el puesto de alguien.
- Colores nuevos `Palette.ClassificationProvisional`, `ClassificationFinal`, `ClassificationEstimated`, `ClassificationArrival` y `ResultsDivider`. `RaceResult.ClassificationPlayerId`: la fila resaltada.
- Comprobado con el piloto: llegando 6º, tabla `FINAL`; con los rivales al 85 % (`RivalField.SetPace` desde la sonda), 1º con 7 `EST` que van pasando a reales. La reordenación solo está cubierta por las pruebas: en la carrera de prueba nadie se adelantó antes de la meta.

## Rivales 3: etapa 1, choques entre naves

(spec `docs/rivales-3-contacto.md` v1.0, rama `feature/rivals-3-contact`; la versión sube a 0.18.0 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. En RACE las naves ya no se atraviesan: chocan entre ellas y contigo con roce, medio y fuerte. Los rivales todavía no miran (etapa 2), así que en la salida se encadenan alcances: es lo esperado.

- Inventario (etapa 0, sin cambios): la dinámica guarda la velocidad aparte del rumbo, así que el empujón de lado no necesitó refactor; no hubo etapa de refactor aparte.
- Se apartan de la spec o la concretan: semiancho de VECTOR **2,63 m** (la spec decía 3,4); el rectángulo usa la caja real del casco, sin centrar en el origen; la altura se compara **sobre la superficie** (con 25° de peralte, dos naves pegadas difieren ~2,2 m en el mundo); el descarte de las 20 m es en planta (con la distancia de carrera, una nave doblada parecería lejos); el rectángulo va en planta, así que en un peralte de 25° cuenta un 10 % menos de ancho.
- Respuesta: la parte del empujón hacia el morro va también al motor (`ShipDynamics.ApplyContact`), porque si no el agarre la deshacía en unas décimas y el de detrás se volvía a meter; la de lado la corrige el agarre y el morro no gira. Tras separar, `ShipPhysics.AfterContactMove` vuelve a pasar la barrera sin que pase tiempo y no pierde un impacto de la primera pasada; la altura la ajusta el paso siguiente.
- Orden del paso: `Player` (prioridad 0) se mueve; `Main` (prioridad 1) llama a `RivalField.StepPhysics` (rivales, contactos y fin del paso de cada rival), luego aplica a tu nave la sacudida y el daño de los golpes, y después su barrera y su recolocación. Tu cámara va un paso por detrás de la separación (centímetros).
- Daño (grupo **Daños** de `Main`, `ContactMediumRammer`…): +1 / 0 / +1 en un medio y +3 / +1 / +3 en un fuerte (embiste / recibe / mutuo), con `DamageModel.AddPoints`; solo en carrera. Sacudida solo si el golpe es contigo.
- Parámetros: grupo **Colisiones** del `Player` (`ShipContactMaxHeight`, `ShipContactCullDistance`, `ShipContactMutualMargin`, `ShipContactCooldown`; umbrales, restituciones, roce, pérdidas y corrección son los de la barrera), grupo **Recolocación** del `Player` (parpadeo) y `PassableAfterRespawn` en **Recolocación** de `Main`.
- Parpadeo: `GeometryInstance3D.Transparency` en las mallas del casco (`ShipHull3D.SetOpacity`), sin tocar materiales. Medido a 144 Hz durante el parpadeo: ningún frame lento (peor 8,6 ms). No se ha probado en un PC flojo.
- F9: casilla `CONTACT` (dura hasta cerrar el juego, no se guarda) y, por rival, puntos y `SHIP` embestidas / recibidos / mutuos, más `RIVAL VS RIVAL`.
- Comprobado con el piloto y la misma parrilla (semilla temporal), `--fixed-fps 60`: con `CONTACT` apagado la carrera es idéntica al commit anterior (vueltas de las 8 naves y posiciones finales); con choques, 27 golpes que cuentan en una carrera, 23 entre rivales, y el daño cuadra con el reparto.
- **Ya pasaba antes, sin tocar**: al recolocar la nave aparece una bola gris en el cielo (parece el humo del casco al reiniciarse con `ClearSmoke`); sale igual en el commit anterior. Arreglado al quitar ese humo (humo de daños, etapa 1).
- Para la etapa 2: recordar el ritmo por rival (± 2 %) y el carril propio en las rectas, que el usuario dejó para comparar con esta spec.

## Rivales 3: etapa 2, trazada clara

(spec `docs/rivales-3-contacto.md` v1.0, sección 8, rama `feature/rivals-3-contact`, versión **0.18.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Los rivales ya no se comen por detrás: se apartan para pasar, siguen detrás o se quedan en su carril.

- **Ritmo por rival** (decisión del usuario, propuesta en la spec 1 de rivales): el común ± hasta un 2 % (`RivalEntry.PaceOffset`, `RivalLineup.PaceSpread`), sorteado después de los pilotos, así naves, pinturas y pilotos salen igual; `RivalDriver.PaceFor` no pasa del 100 %. El PACE de F9 mueve la base y el panel enseña el de cada rival. Sin él, dos rivales con la misma nave no se alcanzaban nunca. El carril propio en las rectas queda para la spec 4.
- `ClearLine` (pura, en `Autopilot/`): `CLEAR`, `PASS L/R` o `FOLLOW` con el tráfico de todas las naves al empezar el paso (`TrafficShip`, que `RivalCar.TrafficOf` saca de cada `IContactShip`, también del jugador). El piloto (`AutopilotDriver.Drive` con desplazamiento, velocidad máxima y límite lateral; sin ellos conduce igual que antes, así el F7 y el equilibrio no cambian) apunta a la trazada desplazada.
- **Se aparta de la spec o la concreta**, porque la versión literal seguía chocando y llevaba a los rivales contra la barrera: el desplazamiento se mide en el punto al que apunta el piloto; empieza donde está la nave (en la salida, su columna de la parrilla; recolocada, el centro) y llega a la trazada a 4 m/s y con el lado libre, así las columnas no se cierran en diagonal; el pasillo va de su carril a la trazada; "nunca hacia donde hay una nave al lado" vale también al seguir su propia trazada (cada nave tiene la suya y en las curvas se cruzan), y mira dónde estará la otra en 1 s; si no puede volver, mantiene su **lateral real** (un desplazamiento fijo respecto a la trazada la llevaba contra la barrera en las curvas: 10–23 impactos medios por carrera); al pasar, el objetivo es un lateral real al lado de la otra, recalculado en cada paso; el desplazamiento nunca va más de 3 m por delante de donde va de verdad; el punto al que apunta nunca pasa de la barrera menos 1 m.
- Boost: la carga de la recta más larga solo con la trazada clara; si al entrar alguien la tapa, espera mientras siga en ella (`RivalDriver.LongestStraight`). Sin carga al entrar, esa vuelta no, como antes.
- F9: casilla `LINE STATES` (`RivalShip.ShowLineStates`, solo depuración, dura hasta cerrar el juego): estado encima de cada rival, a tamaño fijo en pantalla, y su pasillo hasta la distancia de mirada, en `Palette.RivalStateClear` / `Pass` / `Follow`.
- Medido con el piloto en 8 carreras de `circuit_01` (parrilla sorteada con una semilla temporal, `--fixed-fps 60`): **0 golpes medios o fuertes entre rivales** (antes ~23 por carrera), 0–1 impactos y 0–5 roces de los rivales con la barrera; apartados un 20–25 % del tiempo y siguiendo un 5 %; totales de 2:06 a 2:13. Peor frame en la salida a 144 Hz, 15–18 ms frente a 14 ms del commit anterior (un frame lento en una de tres pasadas). No se ha probado en un PC flojo.
- Sin comprobar por el agente: el jugador lento o parado en la trazada y el boost esperando en la recta en el juego (sí en tests), y otros circuitos. El piloto F7 no esquiva: los golpes que quedan suelen ser suyos.

## Rivales 3: parche 1.1, roce por detrás, y rival bloqueado tras una nave parada

(spec `docs/rivales-3-contacto.md` v1.1, rama `fix/rear-contact`, versión **0.18.1**): hechos, con tests de la lógica pura y validados por el usuario. Sustituye a lo que la etapa 1 dice de que todo roce frena a las dos naves.

- Causa medida antes de cambiar nada: dos VECTOR pegadas en línea recta acababan las dos a 345,8 km/h y bajando (solas, 392 y 396); el contacto era continuo y lo único que les quitaba velocidad era la fricción del roce (20 km/h/s a las dos). Ahora van a 393,9.
- Tipo de roce (`GrazeKind`, `ContactResponse.Kind`): el ángulo entre la normal y la dirección media de las dos naves; por encima de 45° es **de lado** y frena como antes (4 % al entrar y 20 km/h/s); 45° o menos, **por detrás**, solo el empujón con restitución 0. Se recalcula en cada paso. `ShipContactSideGrazeAngle` en el grupo **Colisiones** del `Player`. Golpes medios y fuertes, sin cambios.
- F9: `YOUR GRAZE SIDE/REAR/— LOST x KM/H IN 5 S` (`RivalField.PlayerGraze`, `GrazeLossMeter`).
- **Rival bloqueado** (fallo de la etapa 2, encontrado al probar con el jugador parado en la parrilla): un rival justo detrás de una nave parada decidía pasarla, pero mientras su pasillo la pisaba iba a la velocidad de seguirla, 0; parado no puede girar, y sin tocarla el atasco no lo recolocaba. Ahora, al apartarse, nunca baja de 3 m/s (`ClearLineSettings.PassMinSpeed`); en carrera normal nunca se va tan despacio, así que no cambia nada.
- **Descartado, por si se vuelve a intentar**: limitar la velocidad con la distancia de frenada, alargar la mirada hasta ella, no cruzar por delante de la otra y una red de seguridad para cualquier nave del camino. Con el jugador parado mejoraba, pero en carrera normal los golpes entre rivales subían de 0 a 1–5 por carrera y la red de seguridad creaba atascos nuevos.
- Medido en 8 carreras de `circuit_01` por caso (parrilla con semilla temporal, `--fixed-fps 60`): con el jugador parado, terminan los 7 rivales en todas (antes 5–7), 0 golpes contra él y 1 entre rivales en total; con el jugador en marcha (piloto F7), terminan todos y 0 golpes entre rivales en 7 de 8 (1 en la otra, carambola de un golpe del piloto F7).
- **Límite conocido**: la mirada de la spec (máx(30 m, 1,5 s)) se queda corta para frenar ante una nave parada a toda velocidad (~154 m frente a ~164 m de frenada a 370 km/h). En las 8 carreras finales no salió ningún golpe fuerte contra el jugador parado; con los arreglos descartados sí salieron (270–370 km/h).
- Para pruebas automáticas: en un `--script` de `SceneTree`, `_physics_process` tiene que devolver `bool` (si no, el script no carga).

## Rivales 4: etapa 1, perfiles y ritmo

(spec `docs/rivales-4-personalidades.md` v1.1, rama `feature/rivals-4-personality` —la spec dice `feature/rivals-personality`—; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que las secciones anteriores dicen del ritmo de los rivales (`RivalPace` 0,97 común ± `PaceOffset` del 2 % por rival).

- Cada piloto tiene uno de los seis perfiles (tabla 3.3) y su variación fija, guardada en el catálogo. Por el inventario, la reacción del jugador no existe (decisión de siempre) y no se crea; queda como feature para más adelante.
- **Márgenes**: el de recta frena la punta donde manda la punta y el de curva la velocidad de la calibración donde manda la curva; sin radio de 600 m ni transición de 30 m (el límite es el menor de los dos). La frenada multiplica el 90 % de la spec 6. Con recta 1, curva 0,97 y frenada 1 sale el perfil de antes: el F7 y el equilibrio de naves no cambian.
- **Decisión del usuario, cambia la tabla 3.2**: NORMAL al ritmo de los rivales de antes (el usuario ya les ganaba: 2:03.700 con VECTOR frente a 2:06–2:13). Recta / curva: equilibrado 99 / 99, velocista 100 / 96, especialista 98 / 102, agresivo 99 / 99, conservador 99 / 99, técnico 98 / 100. La curva puede llegar al 105 % (al 106 % el piloto aún no roza). WRAITH, retocado a mano a −0,4 puntos en los dos márgenes. Cada punto de recta vale ~0,2 s por vuelta, uno de curva ~0,1 s; la frenada casi no cuenta.
- `BalanceRunner` en modo PERFILES, en `circuit_01`: perfiles a ±0,18 s del equilibrado y pilotos a ±0,35 s en las tres naves; el equilibrado a 0,03–0,12 s del piloto de F7.
- Reacción en el GO: la del piloto ± 0,05 s sorteados en cada salida (sustituye al `PaceOffset`). PACE de F9 y `RivalPaceOffset` del grupo **Rivales** de `Main`: ajuste en puntos (−15…+5, 0 por defecto) sobre los dos márgenes. F9 enseña por rival perfil, márgenes, frenada y reacción; la consola, el perfil en la alineación.
- Medido en carreras sin ventana con el jugador parado: 0 golpes entre rivales en 12 y uno contra él en una; ganan con 2:05–2:08.
- **Para la etapa 2**: los rivales casi no aprovechan el boost (0,02–0,05 s por vuelta): el perfil tiene la punta como techo y sueltan W con el impulso. La spec v1.1 (4.6) ya pide que sigan pisando W. El usuario nota duras las penalizaciones de los golpes; de momento sin cambios.

## Rivales 4: etapa 2, duelo

(spec `docs/rivales-4-personalidades.md` v1.1, rama `feature/rivals-4-personality`; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que las secciones anteriores dicen del boost de los rivales (una carga al entrar en la recta más larga).

- **Rebufo para todas las naves**, el jugador incluido (`Slipstream`, grupo **Rebufo** del `Player`; los rivales usan esos valores). Lo calcula `RivalField` al empezar cada paso; el jugador lo usa en el siguiente (un paso de retraso). En TIME TRIAL no hay nadie: 0. Con W pisado manda el +4 % de punta: el `Drag` solo actúa sin acelerar.
- HUD: chevrons sobre las esferas (10 px sobre 1280×720, ×1,5), también en cabina. Cabina: 10 líneas de aire (`AirLineCount`, `AirLineIntensity` en **Cabina**), propuesta inicial validada por el usuario; no hay líneas de velocidad (`efectos-velocidad` sigue sin hacerse), así que su largo lo calculan ellas.
- Duelo y boost con los rasgos de cada piloto; concreciones en la sección 4.6b de la spec (SLIP solo por encima de 150 km/h y con la de delante como mucho 15 km/h más lenta, hueco de 6 m o 0,15 s; ataque por dentro a menos de 60 m de la frenada y aborto 30 m después; defensa al 60 % del límite lateral; roce de lado con contacto < 0,5: 1 m durante 1 s).
- **Arreglos encontrados al medir**: con el impulso del boost el rival soltaba W (el perfil tiene la punta de techo): ahora usa un perfil con la punta + el impulso y sigue pisando; apartado en recta, la trazada clara le ponía de tope el margen de curva de la punta (venía de la spec 3); la zona de frenada contaba como recta y algunos se pegaban en SLIP al que ya frenaba.
- Medido sin ventana con el jugador en F7 en `circuit_01`: tiempos de los rivales como en la etapa 1 (2:05–2:14) y unos 0,6 golpes medios o fuertes entre rivales por carrera (sin duelo, 0 en 10), sobre todo al llegar a la frenada tras un ataque. Muchos adelantamientos en recta se abortan: el rebufo solo no basta para ponerse a la par; con boost, sí. El usuario lo da por bueno.
- Con el jugador parado en la parrilla (`Main.tscn` sola), los rivales del fondo pueden perder segundos detrás de él en la salida: es el caso artificial del parche 1.1.
- Si hace falta probar el duelo en frenada, el usuario propone un circuito de pruebas técnico (horquillas tras rectas medias, chicane), aparte.

## Rivales 4: etapa 3, errores

(spec `docs/rivales-4-personalidades.md` v1.1, rama `feature/rivals-4-personality`; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario.

- Frenada tardía, salida abierta y mala salida con las frecuencias de la spec, del generador de cada rival (`RivalEntry.Seed` con otra máscara que el de la defensa). Concreciones en la sección 5.3b de la spec.
- **Se aparta de la spec**: medido con un rival solo en `circuit_01`, frenar 5–15 m tarde y acelerar antes en la salida no le costaba tiempo (frena al 90 % de lo que puede y a la salida la trazada ya va por fuera). Cada error sortea lo que pierde (0,3–0,8 s) y baja su objetivo en el tramo del error lo que hace falta: ~0,45–0,6 s por error, con algún roce o golpe medio contra la barrera.
- F9: casilla **ERRORS** (dura hasta cerrar el juego, no se guarda) y `ERR LB / WX / BS` por rival. El panel la vuelve a aplicar al arrancar la carrera: para pruebas automáticas sin errores, hay que apagarla desde ahí, no antes.
- Informe de carrera en la consola (`[Race] Report`) cuando terminan todos los rivales, con el puesto de ese momento; del jugador, puesto, adelantamientos y daño.
- Medido en 6 carreras sin ventana con el jugador en F7: 2–7 errores por carrera, tiempos de 2:04 a 2:15 y menos de un golpe entre rivales por carrera.

## Rivales 4: etapa 4, dificultad

(spec `docs/rivales-4-personalidades.md` v1.1, rama `feature/rivals-4-personality`, versión **0.19.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec 4 de rivales. Sustituye a lo que la etapa 1 dice de los márgenes de los perfiles y del techo de curva (105 %).

- FÁCIL / NORMAL / DIFÍCIL en `GameSession.Difficulty`, leída al montar la carrera (`RivalRaceContext.Difficulty`); SETTINGS solo tendrá que leerla y guardarla. Solo cambia rasgos de los pilotos, nunca la física; sin rubber banding.
- **Decisión del usuario tras probarla**: con la primera tabla ganaba por ~5 s en las tres. La calibración de curva es muy prudente (al 130 % aún no rozan en `circuit_01`; al 140 %, sí). Curva de los seis perfiles +13 puntos (equilibrado 99 / 112, velocista 100 / 109, especialista 98 / 115, agresivo 99 / 112, conservador 99 / 112, técnico 98 / 113), techo de curva 130 %, WRAITH sin variación de recta, y la dificultad mueve recta y curva por separado: FÁCIL −3 / −12, DIFÍCIL +1 / +13 (sección 6.3c de la spec).
- Boost en el mejor momento, como el usuario: salida de curva (a menos de 150 m) hacia una recta de 500 m, con la trazada clara; ADELANTAR y DEFENDER con más de una carga, ÚLTIMA VUELTA solo en la última.
- Objetivos acordados, ganador de la carrera: FÁCIL ~2:08, NORMAL 2:03–2:04, DIFÍCIL 2:00–2:01. Medido sin ventana con solo los rivales en pista: 2:06.5–2:10.4, 2:02.9–2:05.7 y 2:00.2–2:01.9. PERFILES: NORMAL ✓ (vuelta media 39,77 s), FÁCIL 41,33 s, DIFÍCIL 38,94 s. Golpes entre rivales: ~1,2 por carrera en NORMAL y ~1,8 en DIFÍCIL.
- Para medir carreras de rivales sin que estorbe el jugador: con F7 va ahora más lento que ellos y los frena, y parado en la parrilla atasca a los del fondo; hace falta quitarlo de sus naves (temporalmente, en `RivalField`).
- Solo afinado en `circuit_01`: el usuario quiere reajustarlo cuando haya más circuitos.

## SETTINGS: etapa 1, pantalla, modelo y guardado

(spec `docs/settings.md` v1.1, rama `feature/settings`; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. SETTINGS sale del COMING SOON del menú principal. Sustituye a lo que las secciones anteriores dicen de que la dificultad no se guarda.

- Composición C · BRIEFING de `designs/settings.html`: a la izquierda, miga, nombre, grupo · valor, explicación y vista previa 2D; a la derecha, el panel con la lista (filas de 32 px, zona de 540 px que se desplaza sola con 40 px de margen) y RESET DEFAULTS / BACK en fila. Fondo: la rejilla del menú sin la nave. Ratón: pasar elige, clic en flechas, segmentos y OFF / ON, rueda.
- Se aplican al momento: BLOOM (glow de las escenas, también las abiertas, y de la cabina 3D), SPEED LINES (líneas de aire del rebufo), SPEED FOV (FOV por velocidad de la cámara exterior y FOV del boost), COCKPIT SHAKE (vibración de las dos cámaras y de la cabina 3D; no la sacudida por golpes) y DIFFICULTY (siguiente carrera). Se guardan al salir y al confirmar RESET DEFAULTS, en `settings.json`, sin tocar pintura, fantasma ni última nave.
- **Decisiones del usuario**: TUNNEL VISION y PARTICLES en COMING SOON, porque `efectos-velocidad` no está hecha (PARTICLES se activa con los efectos de choque); modo de pantalla por defecto **BORDERLESS** (lo de hoy). Modo, resolución y teclas se ven pero se aplican en las etapas 2 y 3.
- Concreta la spec: la barra lateral de los selectores del juego en vez del rombo de la página; resolución guardada como `1920x1080`, leída sin distinguir mayúsculas.
- Comprobado con capturas por sonda (sin salir de la pantalla, así no guarda): lista, desplazamiento, vistas previas de dificultad, pista y teclas, RESET DEFAULTS / BACK y la pregunta. El resto, el usuario jugando.

## SETTINGS: etapa 2, VIDEO

(spec `docs/settings.md` v1.1, secciones 4.1–4.3 y 4.5, rama `feature/settings`; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Modo de pantalla y resolución ya se aplican. Sustituye a lo que la etapa 1 dice de que modo y resolución se ven sin aplicarse.

- WINDOWED: ventana con marco del tamaño de la resolución, centrada en su pantalla. FULLSCREEN: pantalla completa exclusiva de Godot. BORDERLESS (por defecto): su pantalla completa, lo de siempre. En FULLSCREEN y BORDERLESS la resolución es la del 3D (`Scaling3DScale` = ancho / ancho de la pantalla, 0,1–1); HUD y menús, a la de la pantalla.
- Solo salen las resoluciones que caben en la pantalla donde arranca la ventana; por defecto, la mayor. Una guardada que ya no cabe pasa a la mayor, con aviso.
- Al cambiar modo o resolución se aplica al momento y, 0,5 s después del último cambio, sale KEEP THIS DISPLAY? con `REVERTING IN 10`; REVERT, ESC o el fin de la cuenta vuelven a lo de antes del primer cambio. Con un cambio esperando, ESC saca la pregunta en vez de salir. `DisplayDelay` y `DisplayCountdown` en el Inspector de `SettingsScreen`.
- **Trampa de Godot en Windows**: una ventana del tamaño exacto de la pantalla se da por pantalla completa exclusiva, y al salir de pantalla completa vuelve al tamaño de la primera ventana (1920 × 1080): WINDOWED no salía nunca. Arreglo: `window_width_override` / `window_height_override` = 1600 × 900 en `project.godot` (solo la primera ventana; el juego sigue arrancando en pantalla completa y el lienzo es de 1920 × 1080).
- Límite conocido: WINDOWED a la resolución de la pantalla deja la barra del título fuera.
- Comprobado con sondas (sin guardar): WINDOWED a 1920 / 1600 / 1280, FULLSCREEN, BORDERLESS y vuelta, con modo, tamaño y escala del 3D esperados. Para que una sonda espere la pregunta, por tiempo, no por frames (a 144 Hz 0,5 s son 72 frames).

## SETTINGS: etapa 3, CONTROLS

(spec `docs/settings.md` v1.1, secciones 6.1–6.3, rama `feature/settings`; la versión sube en la etapa 4): hecha, con tests de la lógica pura y validada por el usuario. Las teclas de conducción se cambian en SETTINGS. Sustituye a lo que la etapa 1 dice de que las teclas se ven sin aplicarse.

- Inventario: acelerar, frenar, girar y la cámara iban con teclas fijas en `Player`. Ahora son acciones de `project.godot`: `accelerate`, `brake`, `steer_left`, `steer_right` (W/S/A/D primero y la flecha detrás) y `camera` (C), todas con teclas **físicas**; `boost`, `drift` y `pause` ya existían. Los menús siguen con sus `menu_*`, que SETTINGS no toca.
- ENTER o clic en la tecla: `PRESS A KEY` en naranja, parpadeando (0,6 s). La tecla nueva funciona al momento; si la tenía otra acción, se intercambian (`SWAPPED WITH BRAKE`). ESC cancela sin salir de SETTINGS; F1–F12 se ignoran. PAUSE, fija en ESC. RESET DEFAULTS devuelve también las teclas.
- **Decisión técnica**: la segunda tecla de otra acción (las flechas) tampoco vale, así ninguna tecla hace dos cosas y las flechas no cambian nunca.
- Archivo: sección `controls` de `settings.json`, por nombre (`"keyBoost": "E"`, `"SHIFT"`, `"#código"` si no tiene nombre), sin PAUSE. Una tecla que falta, no se conoce o no vale, por defecto con aviso; si dos acciones comparten tecla, todas por defecto.
- Comprobado con sondas (sin guardar): cambiar e intercambiar, F9 ignorada, ESC cancela sin salir, menús intactos; en carrera, W acelera y C cambia de cámara con las acciones nuevas. Para simular una tecla física en una sonda: `InputEventKey` con `physical_keycode`.

## SETTINGS: etapa 4, desde la pausa

(spec `docs/settings.md` v1.1, sección 7.2, rama `feature/settings`, versión **0.20.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen de las opciones de la pausa.

- Pausa de RACE: CONTINUE · SETTINGS · RESTART · BACK TO MAIN MENU (separador de 204 px). TIME TRIAL conserva GHOST (decisión del usuario): CONTINUE · GHOST · SETTINGS · RESTART · BACK, con la franja a 320 px (`GhostBandHeight`) para que quepan las cinco.
- SETTINGS es la misma pantalla del menú, hija de `PauseMenu` en su capa (10), con la carrera congelada detrás y atenuada al 80 % (`SettingsDimOpacity`) y `PAUSE · SETTINGS` en la miga. Mientras está abierta, la pausa no lee el teclado (ESC es de SETTINGS); BACK / ESC guardan y vuelven a la pausa con SETTINGS elegida. Al continuar, la nave ignora lo pulsado hasta soltarlo, como siempre.
- Todo se aplica al momento también desde la pausa: efectos, teclas, modo y resolución (con su confirmación); la dificultad, en la siguiente carrera (RESTART ya la usa).
- Comprobado con sondas en RACE (pausa → SETTINGS → ESC → pausa con SETTINGS → continuar) y la pausa de TIME TRIAL. Ojo: salir de SETTINGS en una sonda guarda `settings.json`.

## Efectos de choque: etapa 1, barrera

(spec `docs/efectos-1-choques.md` v1.0, rama `feature/fx-collisions`; la versión sube a 0.21.0 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Los choques contra la barrera de todas las naves (RACE y TIME TRIAL) sacan chispas en trazos, destello con rayos (y onda en el fuerte) y humo en medios y fuertes; solo visual. Entre naves, en la etapa 2.

- PARTICLES sale del COMING SOON (decisión del usuario): LOW / MEDIUM / HIGH al 25 / 50 / 100 % de chispas, humo y sus máximos, guardado en `effects`; texto *Amount of sparks and smoke from crashes*. Un `settings.json` de antes avisa una vez de que falta y usa HIGH.
- `Main` pasa a `CollisionEffects` el `LastBarrierTouch` del jugador y el de cada rival en cada paso de física, después de la barrera del jugador; `Player.PlanVelocity`, nuevo. Un golpe dentro de la espera llega como roce: saca chispas de roce, no la ráfaga.
- **Decisión del usuario**: el destello de la barrera (`FlashAhead` del `Track`, para todas las naves) y el punto de las chispas (`BarrierContactAhead` de `CollisionEffects`) van **2 m por delante** del centro de la nave, no 1,3 m hacia la popa. Adelantarlos más para verlos por el cristal dejaba de parecer real; en su lugar, desde la cabina se nota el choque: luz naranja de las chispas por el lado tocado (omni en la cabina 3D, `Cockpit3DView.SetCrashLight`, y tinte en ese borde, `CockpitTints.SparkLeft` / `SparkRight`), temblor fino mientras se roza (con COCKPIT SHAKE, por `Cockpit.SetShake` y la mitad en la cabina 3D) y un 25 % de chispas que suben más al rebotar en la barrera. Grupo **Cabina: choques** del `Player`; `Main` llama a `Player.FeelBarrier` en cada paso. Comprobado en cabina de VECTOR con un roce forzado: borde y pilar derechos en naranja. Sin probar en BLADE ni HAMMER.
- Se aparta de la spec por la maqueta (sección 14 de la spec): alguna chispa sale algo hacia la barrera y rebota; redondeo de las mitades hacia arriba (3 bocanadas en LOW con un fuerte, no 2).
- Comprobado con sondas en RACE (`Main.tscn` sola, archivos del usuario apartados y devueltos): golpe fuerte con onda, medio con humo y roce a 289 km/h con trazos detrás, sin errores. A 144 Hz, 4 s de choques en la salida: 0–4 frames lentos y peor frame 16–25 ms, igual que sin efectos (1–3 y 22–23 ms). No medido con 3000 chispas vivas ni en un PC flojo. Cabina, pausa, PARTICLES en LOW y TIME TRIAL los validó el usuario jugando.

## Efectos de choque: etapa 2, entre naves

(spec `docs/efectos-1-choques.md` v1.0, rama `feature/fx-collisions`, versión **0.21.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Los contactos entre naves de RACE (también entre dos rivales) sacan chispas naranjas, destello que se mueve con ellas y humo en medios y fuertes; el roce por detrás no saca nada.

- `ShipContactEvent` gana punto, normal y `Facing` (solo para los efectos; el choque no cambia). `Main` pasa los `Events` del paso a `CollisionEffects.ShipContact` con la velocidad del que embiste o la media.
- La luz y el temblor de la cabina también se encienden con un roce de lado o un golpe con tu nave, en el lado donde queda el punto (`Player.FeelShip`; `FeelBarrier` + `StepCrashFeel`).
- **Decisión del usuario, toques por detrás con tu nave** (fuera no cambia nada): un roce por detrás solo tiembla en cabina, a la mitad (`CrashRearGrazeRumble`); un golpe por detrás enciende un fogonazo suave detrás si te embisten (dos omnis tras el asiento, arriba y a la altura de los mandos, la de abajo a la mitad) o delante si embistes tú (`CrashEndLightEnergy` 0,5, sin tinte). Grupo **Cabina: choques** del `Player`. Comprobado en cabina de VECTOR con un golpe forzado: techo, pilares y rebordes de los mandos en naranja, sin quemar. Sin probar en BLADE ni HAMMER.
- Comprobado con sondas en RACE: golpes medios y fuertes con rivales, con onda y humo; rendimiento como en la etapa 1. Roce de lado sostenido, CONTACT apagado en F9, naves terminadas atravesables y golpes entre rivales los validó el usuario jugando.

## Brillo de levitación fuera

(decisión del usuario, al empezar `docs/efectos-2-derrape.md`): la mancha azulada bajo los cascos 3D ya no existe, ni en tu nave ni en los rivales (`HoverGlow`, `HoverGlowShape`, `GlowTransform` y `HullHoverGlow` del grupo **Casco 3D**). Sustituye a lo que las secciones anteriores dicen de él. Puede volver más adelante: está en el historial.

## Efectos de derrape: etapa 1, marcas

(spec `docs/efectos-2-derrape.md` v1.1, rama `feature/fx-drift`; la versión sube a 0.22.0 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Al derrapar en el suelo con más de 4° de deslizamiento, la nave deja dos líneas naranjas finas bajo las puntas de las alas (95 % del semiancho de colisión), una muestra cada 0,8 m, que duran 6 s y se apagan en 2 s; brillo 0,32 × (0,35 + 0,65·d), con d de 0 a 1 entre 4° y 22°. Solo visual.

- Inventario: el derrape se lee de `ShipDynamics` (`Drifting`, `SlipAngle`; el `Player` los expone, con `CollisionHalfWidth` y `DriftContact` de la nave que se ve). **Los rivales no derrapan nunca** (su piloto no pulsa la tecla): `Main` ya les pasa su derrape, pero no dejan nada. El ángulo máximo del juego es 60° (la maqueta, 24°): los 22° se alcanzan sin problema. Contravolanteando, la nave se inclina al otro lado, pero el lado del roce sigue saliendo del deslizamiento, como dice la spec.
- Puntas (`DriftContactShape.TipZ`, sacadas de los scripts de Blender: los manifiestos no guardan los bordes de las alas): VECTOR z 2,7 (popa de la punta del ala), BLADE 3,6 (final de las puntas traseras), **HAMMER −2,2, los patines de las puntas caídas de los canards, delante** (decisión del usuario: no tiene alas detrás).
- `CollisionEffects` lo dibuja: `DriftShip` en cada paso de física (lo llama `Main` en `UpdateCollisionEffects`, para tu nave y la de cada rival), `CutDrift` al recolocar y una malla de líneas en suma para todas las naves (`DriftMarks`). Grupo **Derrape** de su Inspector; el color sale de `Palette.Orange`.
- Comprobado con una sonda en TIME TRIAL con VECTOR (derrape a cada lado): marcas detrás de las puntas. El resto (BLADE, HAMMER, peralte, cresta, pausa, RESTART), el usuario jugando.

## Efectos de derrape: etapa 2, chispas y foco

(spec `docs/efectos-2-derrape.md` v1.3, rama `feature/fx-drift`, versión **0.22.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Al derrapar salen chispas del borde interior del ala y un foco de chispas en el punto que más roza. Solo visual.

- **Decisión del usuario, cambia la spec**: la mancha naranja en la pista y el halo de 1,4 m no gustaban; los sustituye un **foco de chispas**: núcleo blanco caliente de 0,2 m (`DriftCoreSize`) y halo naranja de 0,9 m al 35 %, de cara a la cámara, chisporroteando (0,7 + 0,3 · sen(97t) · sen(61t), con desfase por nave). El 60 % de las chispas sale de él en chorro estrecho (±0,3 m/s), el resto a lo largo del borde (±1 m/s a lo largo y en vertical, no a los lados: así todas salen hacia fuera con 2 m/s o más), y 8 brasas por segundo × d.
- **Decisión del usuario, cambia la spec**: chispas y foco nacen **en el ala, a su altura real** (con la inclinación y el cabeceo de la nave que se ve: `Player.HullTransform`, `RivalShip.HullTransform`), 0,2 m por debajo del borde (`DriftFocusDrop`, ajustado por el usuario), no a 8 cm sobre la pista: la nave va a 2 m y se veían separadas de ella. Las marcas siguen en la pista.
- Borde y foco por nave (`DriftContactShape`, de los scripts de Blender): VECTOR borde de ataque del ala de z 0,2 (55 %) a la punta (z 2,7), y −0,08, foco en la punta (z 2,45); BLADE el filo del fuselaje de z 0,2 (70 %) al final de las puntas (z 3,6), y 0,01, foco en z 3,4; HAMMER el patín del canard (z −2,35 a −2,05, 98,6 %, y −0,52), foco en z −2,2.
- Parámetros en el grupo **Derrape** de `CollisionEffects` (chispas, chorro, brasas, bajada, núcleo y halo). Para cambiar un valor por defecto desde fuera del editor, el editor abierto sigue enseñando el viejo hasta reiniciarlo (su Build no recarga un DLL ya compilado).
- Comprobado con una sonda en TIME TRIAL con las tres naves en cámara exterior. Cabina, PARTICLES en LOW, rozar la barrera derrapando y los fps, el usuario jugando; los rivales no derrapan.

## Efectos de aterrizaje

(spec `docs/efectos-3-aterrizaje.md` v1.1, rama `feature/fx-landing`, versión **0.23.0**): hechos, con tests de la lógica pura y validados por el usuario. Al aterrizar con caída media (3–8 m/s) o fuerte (≥ 8 m/s), con los umbrales de la sacudida de `pista-3d`, salen chispas en trazos desde la panza (20 / 70 + 12 brasas en HIGH) y polvo gris bajo a los lados (4 / 12 bocanadas). Todas las naves, RACE y TIME TRIAL; el fantasma no. Solo visual: sacudida y compresión no cambian.

- Inventario: `ShipVertical.Landed` / `LandingSpeed` en cada paso (el `Player` los expone con `JustLanded`, `LandingSpeed`, `LandingThresholds` y `ExteriorProfile`); `Main` los pasa a `CollisionEffects.Landing` en `UpdateCollisionEffects`, para tu nave y para cada rival (`car.Physics.Vertical`).
- **Decisiones del usuario, cambian la spec**: las chispas nacen 6 cm por debajo de la **panza real** de la nave (`ShipVisualProfile.BellyY`, la y mínima del manifiesto, con su inclinación), no a 6 cm de la pista, porque la nave flota a 2 m; las distancias de lado del polvo (0,5–1,8 m, de la nave de la maqueta, de 1,87 m de semiancho) se **escalan con el semiancho** de cada nave. El polvo va a 0,3 m de la pista. Lo del brillo de levitación de la spec no aplica (ya no existe).
- El humo de los choques no cambia: cada bocanada de polvo lleva su `SmokeStyle` (frenado 2,2 / 0,6, opacidad 0,38, entrada 0,08 s, alto 0,7 × el ancho y tope a 0,5 m de la barrera). Comparten los máximos de 3000 chispas y 120 bocanadas y PARTICLES.
- Comprobado con una sonda en TIME TRIAL en TEST HILLS con VECTOR y el piloto: aterriza a ~0,07 m/s (sin efectos, correcto), porque llega a la cresta a ~298 km/h; con un aterrizaje medio y uno fuerte forzados en esos puntos, chispas y polvo en la bajada en cámara exterior. Aterrizajes reales, cabina, BLADE, HAMMER, rivales, barrera, LOW, pausa y RESTART, el usuario jugando. El polvo hereda el 50 % de la velocidad, como la maqueta: a 300 km/h queda pronto detrás de la cámara exterior.

## Humo de daños: etapa 1, humo nuevo

(spec `docs/efectos-4-humo-danos.md` v1.1, rama `feature/fx-damage-smoke`; la versión sube a 0.24.0 en la etapa 2): hecha, con tests de la lógica pura y validada por el usuario. Sustituye a lo que las secciones anteriores dicen del humo de daño de los cascos 3D (`CpuParticles3D`, 7 / 20 por segundo): ya no existe, ni `ClearSmoke` / `ClearHullSmoke`, y con él desaparece la bola gris que salía en el cielo al recolocar. El parpadeo de luces no cambia (las quemaduras, ver **Daño visible del casco**).

- En RACE, con daño 2, penacho gris (6,5 bocanadas/s) desde `Smoke`; con daño 3, casi negro y denso (10 + 7 + 7) desde los tres focos. Hereda la velocidad de la nave menos un retraso (6 %, entre 1,5 y 7 m/s): estela corta pegada a la nave a cualquier velocidad; en las curvas sigue la trayectoria que llevaba. Todas las naves; al recolocar se borra el de esa nave.
- Focos (perfil visual, 5 cm sobre la piel, medidos en los `.glb`): VECTOR (±0,75, 0,50, 2,20) y (1,84, 0,18, 1,60); BLADE (±0,60, 0,35, 2,40) y (1,10, 0,19, 2,00); HAMMER (0,40, 1,33, −0,06) y (±0,45, 0,72, 2,50).
- **Decisiones del usuario, cambian la spec**: máximo **420** bocanadas (la maqueta; la spec decía 300, y 8 naves en nivel 3 llenan casi 300); las brasas de la etapa 2 en un sistema aparte (las chispas de los choques no admiten gravedad ni vaivén por chispa); el humo se ordena de lejos a cerca cada frame. En LOW con tres focos salen 2 + 1 + 1 en el primer segundo (un acumulador por foco), 6/s de media.
- **Rendimiento** (el usuario notaba la carrera más lenta con el humo en la cara; medido a fondo, era efecto visual): con el humo pegado a la cámara (hasta ~220 bocanadas en pantalla, persecución y cabina, con y sin vsync, con un depurador conectado como F5) no baja de 144 fps y la GPU no cambia (~1,2–2 ms). Lo que sí se arregló, porque ya pasaba antes: pausas del recolector de .NET de 12–27 ms cada pocos segundos y un pico de ~20 ms al subir el daño.
  - Basura: rehacer una malla con arrays de C# dentro de un `Godot.Collections.Array` crea objetos con finalizador; el humo va en un `MultiMesh` con `RenderingServer.MultimeshSetBuffer` y un `float[]` fijo, y las demás mallas de `CollisionEffects` reutilizan su array y los opcionales de `AddSurfaceFromArrays`. Los textos en `SetShaderParameter("…")` e `IsAction…("…")` crean un `StringName` con finalizador en cada llamada: en `TrackElements`, `Track`, `Player`, `PauseMenu`, `Main`, `ShipHull3D`, `EdgeFlickerMaterial` y los paneles de depuración van como `static readonly StringName`. En `Main`, bucles `for` sobre `_rivals.Ships` y los contactos (un `foreach` sobre una `IReadOnlyList` crea un enumerador). De ~2,2 MB/s a ~0,7–0,9 MB/s y, en 18 s con daño, como mucho una recolección pequeña.
  - Subir el daño: encender el detalle de las quemaduras cambiaba de shader y Godot compilaba ~14 pipelines por nave en pleno golpe. Ahora va siempre encendido con un píxel transparente y solo cambia la textura: sin pico. Las tres naves sin daño salen idénticas al píxel al commit anterior.
  - **Para no volver a meter basura**: en lo que corre cada frame o cada paso, nada de textos en llamadas a Godot que piden `StringName`, nada de `foreach` sobre interfaces, LINQ ni lambdas, y nada de arrays de Godot nuevos. Para medir: `GC.GetAllocatedBytesForCurrentThread` alrededor del sospechoso y `GC.CollectionCount`; un `GD.Print` con la salida por una tubería cuesta hasta 15 ms; una ventana tapada mientras se usa el PC va a ~64 Hz y falsea la medida.
- Sin probar por el agente: chocar de verdad hasta los niveles 2 y 3, frenar hasta pararse, recolocarse con daño y TIME TRIAL (los validó el usuario jugando).

## Humo de daños: etapa 2, fuego y brasas

(spec `docs/efectos-4-humo-danos.md` v1.6, rama `feature/fx-damage-smoke`, versión **0.24.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec y las de efectos de nave. Sustituye a lo que la etapa 1 dice del penacho (A · PENACHO) como humo de daños y de los focos a 5 cm de la piel.

- **Decisión del usuario, B · ENVUELTO** (la otra variante de la maqueta): el penacho le parecía una nube demasiado grande. El humo va en los ejes de la nave y se mueve con ella: nace junto al foco, sale hacia la popa a 1,5–3,2 m/s y hacia fuera por el lado de su foco, vida y radio final × 0,85. `DamageSmokeWrap` en el Inspector de `CollisionEffects` (en false, A · PENACHO, que sigue en el código).
- Con daño 3, el humo sale naranja el primer 30 % de su vida (peso 0,8) y se apaga a gris.
- **Decisión del usuario, fuego distinto del de la maqueta** (las 4 gotas apiladas parecían largas y de hoguera): **una llama por foco** dibujada por un shader con ruido fbm que corre por su eje, con base ancha, cola que ondula y se rompe en lenguas, núcleo amarillo claro, cuerpo naranja y bordes rojo oscuro, en suma; 0,40 m de largo y 0,22 m de ancho a tamaño 1, con el largo entre 0,85 y 1,15. **Barrida por el viento**: su eje va de la vertical (parada) a casi hacia atrás contra la velocidad (del todo desde 55 m/s, sigue subiendo un 40 %), se alarga ×2 y se estrecha un 20 %. **Llamaradas**: en cada tramo de 3 s, con un 55 %, una de 0,25 o 0,6 s (alternas entre tramos y entre focos vecinos, ± 20 %): largo × 1,8, ancho × 1,35 y brillo × 1,3, también el halo. Halo pequeño y tenue (0,8 m, 0,12). **Tamaños distintos**: 1 en `Smoke`, 0,7 en `Smoke2`, 0,5 en `Smoke3`. **Pegado al casco**: nace en la piel bajo cada foco (`SkinGaps`, medidos en los `.glb`: VECTOR 0,22 / 0,22 / 0,05 m, BLADE 0,13 / 0,13 / 0,05, HAMMER 0 / 0,05 / 0,05); parada, la base se mete 6 cm en la piel; inclinada, nada (si no, se quedaba dentro de la góndola redonda de VECTOR).
- Brasas: 3/s con daño 2 y 5 por foco con daño 3 (× PARTICLES), máximo 400, gravedad 2 m/s² y vaivén lateral, trazo con la velocidad relativa a tu nave; sistema aparte de las chispas de los choques.
- Fuego y brasas se dibujan **después del humo** (`RenderPriority` 1): con el humo oscuro encima, el fuego se veía apagado. Llama y halo en `MultiMesh` con búfer fijo y brasas en un `ImmediateMesh`: sin basura por frame. Tu fuego no se dibuja en cabina; tu humo y tus brasas sí. Recolocar borra humo y brasas de esa nave; el fuego sigue. La pausa lo congela todo (el ruido y las llamaradas van con el tiempo de la carrera).
- Comprobado con sondas en RACE (daño forzado, piloto, persecución y cámara orbital, las tres naves, parada y a fondo): la pausa congela el fuego al píxel. Con las 8 naves ardiendo, frame medio +0,07 ms, peor frame 6–11 ms y ninguna recolección del GC en 6 s. Cabina con daño 3, PARTICLES en LOW, ir detrás de un rival ardiendo y los fps con varios rivales dañados, el usuario jugando.

## Daño visible del casco

(spec `docs/efectos-5-danos-casco.md` v1.0, rama `feature/fx-damage-smoke`, versión **0.25.0**): hecho, con tests de la lógica pura y validado por el usuario. Propuesta del agente, aceptada sin maqueta. Sustituye a lo que las secciones anteriores dicen de las **quemaduras** de los cascos 3D (máscaras `hull_scorch_1/2/3.png` por la UV2, que oscurecían la pintura en manchas por todo el casco): ya no existen, ni sus archivos, ni su escritura en `art/blender/hull_vector.py`, ni la entrada `scorchMasks` de los manifiestos. El parpadeo de las luces y las reglas del daño no cambian. Solo RACE, todas las naves.

- **Rozaduras** donde se choca: cuatro zonas que solo suben en la carrera (también tras recolocar): roce 0,15/s, medio +0,25, fuerte +0,5, tope 1. Barrera → su costado; otra nave → la zona del punto del contacto (más allá del 60 % de la caja hacia el morro o la popa, esa zona). Se ven como pintura desgastada y **arañazos largos a lo largo de la nave**, de metal claro poco metálico (muy metálico solo reflejaba el entorno oscuro y salía negro).
- **Hollín** alrededor de los focos del humo, en la piel: nivel 2, `Smoke` (0,9 m, 0,8); nivel 3, los tres (1,4 m × 1 / 0,75 / 0,55, 0,95). **Grietas** incandescentes con daño 3, finas, hasta el 45 % del radio del hollín, latiendo; la pausa las congela.
- Conexión: `Main.UpdateCollisionEffects` pasa los roces y golpes de cada paso a `Player.WearBarrier` / `WearShip` y a `RivalShip.WearBarrier` / `WearShip`; cada nave lo lleva a `Spaceship.SetHullWear` solo cuando cambia.
- **Trampas ya resueltas**: las piezas de los `.glb` traen cada una su transformación (por eso la pasada recibe la inversa de la raíz del modelo y no usa `VERTEX` tal cual); algunas, como el fuselaje de VECTOR, traen las caras y las normales al revés, así que la pasada va por las dos caras y decide el costado por la posición, con la normal sin signo.
- Comprobado con una sonda en RACE, nave parada en la parrilla y cámara orbital, desgaste y daño forzados, en las tres naves. Rozaduras de verdad conduciendo, desgaste parcial, rivales dañados, pinturas perladas de VECTOR, la pausa con grietas y los fps, el usuario jugando.
- **Cristal de la cabina** (spec v1.1, sección 6, pedido por el usuario): con daño 1 / 2 / 3, 3 / 6 / 10 picadas, 1 / 2 / 3 grietas largas quebradas que salen de ellas, se ramifican y se alargan por el mismo camino al subir de nivel (gris humo al 45 %, elegido por el usuario, ~1,5 px) y 0 / 1 / 3 manchas con salpicaduras (al 30 %), por casi todo el cristal y empujadas hacia los bordes, en sitios sorteados una vez por carrera; para que no parezcan pegatinas, se apagan a trozos a lo largo y cogen la luz de la cabina (boost, daños, chispas) con una cara de fractura por tramo, sin brillo propio (validado así por el usuario: un brillo base las hacía demasiado visibles; el mundo no llega al `SubViewport` de la cabina, así que no hay refracción real); el usuario descartó una primera versión de grietas en estrella; pegadas al cristal (pasada detrás de `M_GlassSmudge`, que tienen las tres cabinas, en los ejes de la pieza), tapadas por pilares y arco. Solo RACE y tu cabina. Comprobado con una sonda en las tres cabinas con daño 1, 2 y 3 forzado (con daño 3, ~6,9 ms de media a 144 Hz, peor frame < 10 ms); conduciendo y con F10, el usuario jugando.
- **Cristal de la cabina por fuera** (spec v1.2, sección 7, pedido por el usuario): las mismas marcas en las piezas de cristal de los cascos 3D (`Canopy_Glass` de VECTOR y BLADE, las tres `glass` de HAMMER), para todas las naves en RACE, proyectadas sobre las dos medidas más largas de cada pieza; más claras y opacas que dentro (gris claro al 85 %), porque el cristal brillante se comía el gris humo. Comprobado con una sonda en cámara de persecución y orbital en las tres naves; rivales dañados, el usuario jugando.

## Toberas: etapa 1, llama nueva

(spec `docs/efectos-6-toberas.md` v1.1, rama `feature/fx-thrusters`; la versión sube a 0.26.0 en la etapa 3, ya hecha): hecha, con tests de la lógica pura y validada por el usuario. Primera spec de la segunda tanda de efectos de nave (6 toberas, 7 estelas, 8 luces de la nave, 9 visión túnel; el 5 es `efectos-5-danos-casco`). Todas las naves llevan llama en las toberas: tú y los rivales en carrera, el fantasma y el fondo del menú; el holograma y las naves de prueba, no.

- **`efectos-velocidad` sigue sin hacer**: su sección 5 (la tobera de líneas) queda sustituida por esta spec antes de hacerse; el resto (visión túnel, líneas de velocidad, FOV, partículas y chispas de las toberas, estelas) sigue fuera. No había tobera vieja que quitar. Esta spec define su propio `th` = velocidad / punta base.
- Llama de dos capas por boca (penacho y núcleo), dos conos de una malla compartida de 28 × 28 deformados por un shader sin luz, en suma, sin escribir profundidad, con ruido fbm de la maqueta (`designs/efectos-toberas.html`). Reacciona a acelerar, soltar, frenar (se encoge y titila), girar (la tobera de fuera hasta un 28 % más larga), derrapar (la punta hacia dentro de la curva) y boost (blanco cálido, naranja y rojo, con el anillo de encendido en cada boca, la segunda 0,04 s después). Se actualiza en `_Process` con lo que la nave le pasa en cada paso de física: la pausa la congela.
- **Inventario** (spec 2.1): bocas `Exhaust_L/R` de los cascos 3D, en el mismo sitio que las del wireframe. **Escala y achatado de la boca, los de las specs de los cascos**: VECTOR 1 / 0,46, BLADE 0,67 / 0,35 y llama × 0,85, HAMMER 0,79 redonda. `βmáx` = 22° (la maqueta y `DriftIntensity`), no los 60° del juego. Puntos del retroempuje ya en el perfil, para la etapa 3.
- **Decisión del usuario**: la llama de HAMMER sin boost es **naranja** (núcleo `#FFB46A`, medio `#FF5A14`, fuera rojo oscuro), como decidió su spec de casco; con boost, la de todas. La boca del casco 3D (`ShipHull3D.SetNozzleGlow`) toma el color medio y su emisión sigue la potencia (con P = 0,3 sin boost, la de siempre): **VECTOR y BLADE pasan de azul a cian**; HAMMER sigue naranja.
- Se apartan de la spec o la concretan: los colores no salen de `Palette` (como los demás efectos: los de boost en `ThrusterFxSettings` y los normales en el perfil de cada nave), pasados tal cual da la maqueta; el ruido corre integrado (`∫ vr dt`), porque `t × vr` daba saltos con la carrera avanzada; los ajustes, en `ThrusterFxSettings` y los principales en el grupo **Toberas** del Inspector del `Player` (`ThrusterBrightness` para ajustar con el glow, tiempos, encendido, largo, empuje de fuera, doblado, `βmáx` y anillo), que también usan los rivales; fantasma y menú, los de por defecto.
- En la cuenta atrás, la llama ruge con W (se lee el teclado aparte, solo visual); terminada, sin gas. Los rivales guardan su entrada (`RivalCar.LastInput`). El fantasma va siempre con gas, con la velocidad de su pose, sin boost, y su intensidad × su opacidad (`GhostShip.SetShip`). Recolocación, `PlaceAt` y recolocación de un rival: al ralentí al momento. En cabina tu llama no se ve; las de los rivales, sí.
- Comprobado con capturas en RACE con VECTOR (ralentí, a fondo, girando, frenando) y el menú sin errores; `hint_screen_texture` probada en la carrera para la etapa 2. Boost, derrape, BLADE, HAMMER, rivales, fantasma y el brillo, el usuario jugando. Rendimiento sin medir (4 conos por nave): prueba 13 de la etapa 2.

## Toberas: etapa 2, diamantes, calor y luz

(spec `docs/efectos-6-toberas.md` v1.1, sección 5, rama `feature/fx-thrusters`; la versión sube a 0.26.0 en la etapa 3): hecha, con tests de la lógica pura y validada por el usuario. Solo en carrera (tú y los rivales); el fantasma y el menú siguen solo con la llama (`EnableThrusters(…, full: false)`).

- **Diamantes de choque**: bandas brillantes quietas dentro del penacho, desde el 60 % de potencia y sobre todo con boost (`ThrusterDiamonds`).
- **Calor**: un plano de cara a la cámara detrás de cada boca que desplaza la imagen con dos ruidos, dentro de una elipse, con `hint_screen_texture`; con PARTICLES en LOW no se dibuja. Se dibuja **antes que las llamas** (prioridad −1): la textura de pantalla no lleva lo transparente y, después, borraba la llama de detrás. **Decisión del usuario tras probarlo**: como el desplazamiento es de pantalla, una nave lejana se veía doble (espectros a 2–3 m de ella); ahora va con toda su fuerza hasta 8 m de la cámara, × 8 / distancia más lejos y se apaga de 30 a 60 m (`ThrusterHeat`, `ThrusterHeatReference`, `ThrusterHeatFadeStart`, `ThrusterHeatFadeEnd`).
- **Luz en el casco**: una `OmniLight3D` por boca, 0,7 m detrás, rango 7 m, sin sombras, en la capa de su casco (`Spaceship.Hull3DLayer`), del color medio de su llama: **naranja en HAMMER**. Solo con casco 3D. `E0` = **4** (`ThrusterLightEnergy`; con el 1 de la spec la popa apenas se teñía). Límite conocido: los rivales comparten capa, así que la luz de uno toca a los que tenga a menos de 7 m.
- Medido en RACE con VECTOR y las 8 naves, 8 s a fondo desde el GO, a 144 Hz: frame medio igual (6,95 ms); sin vsync, 2,52 ms con las toberas y 1,85 sin ellas (unos 0,67 ms). Los frames lentos que salen (GO y hacia los 7 s) salen igual con las toberas apagadas. No se ha probado en un PC flojo.

## Toberas: etapa 3, retroempuje y daño 3

(spec `docs/efectos-6-toberas.md` v1.1, secciones 6 y 7, rama `feature/fx-thrusters`, versión **0.26.0**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec de las toberas.

- **Retroempuje**: al frenar por encima de 20 km/h, dos chorros azules cortos en el morro (los puntos de `ThrusterShape.Retro`), con la misma malla y shader que la llama, redondos, sin diamantes ni doblado ni escala de la boca, con su ruido (velocidad 12). Solo en carrera; en tu cabina no se ve.
- **Daño 3** (solo RACE: el nivel llega por `ThrusterInput.DamageLevel`, el tuyo con `CockpitDamageEnabled` y el de cada rival el suyo): por tobera, cortes al 15 % (18 % de probabilidad, 0,05–0,12 s, esperas de 0,12–0,5 s) que bajan llama, boca, luz y calor, y chasquidos naranjas cada 0,4–1,2 s, escalados con la boca. Semilla por nave (de su desfase). Convive con el fuego y el humo de daños.
- Comprobado con capturas en RACE con VECTOR y daño 3 forzado con una sonda temporal (cortes y chasquidos junto al humo; los chorros del morro, con la cámara orbital F4: desde la de persecución los tapa el casco). Pausa, recolocación, fantasma, BLADE y HAMMER, el usuario jugando.

## Estelas: etapa 1, cinta

(spec `docs/efectos-7-estelas.md` v1.0, rama `feature/fx-trails`): hecho, con tests de la lógica pura y validado por el usuario. Cinta de luz por punta de ala, tú y los rivales; ni el fantasma ni el menú.

- `efectos-velocidad` 6.2 nunca se hizo: no había líneas que quitar ni tests que adaptar.
- **Decisión del usuario**: la carga por giro sale de la **dirección de la marcha** (la velocidad), no del morro (`Yaw`), como la maqueta; con el morro, entrar en un derrape la disparaba.
- **Decisión del usuario, tras probarla**: la mitad de larga (`LifeScale` 0,5: 0,575 s a la punta, 0,8 s de máximo), el 80 % de ancha (`WidthScale`) y brillo 0,7. Los valores de la spec siguen en el código y estos los multiplican.
- Colores en el proveedor (`WingTrailColors`), no en `Palette`, como los de las toberas: la lógica es pura.
- Solo se guarda una muestra si la punta se ha movido: sin interpolación de la física, la nave se mueve a 60 Hz aunque se dibuje a 144. La carga se calcula en cada paso de física (`Move`) y se suaviza en cada frame.
- Medido en RACE con 8 naves a 144 Hz: ~30 µs por nave y frame (peor ~0,2 ms). 6 pasadas de 20 s con estelas y 6 sin ellas: frames lentos sueltos en las dos, en carreras con choques.

## Estelas: etapa 2, pulsos

(spec `docs/efectos-7-estelas.md` v1.0, versión **0.27.0**): hecho, con tests de la lógica pura y validado por el usuario. Cierra la spec.

- **Decisión del usuario, tras probarlo**: **sin vórtice** (sección 5.1 y prueba 10): no le gustó. La estela es la de la etapa 1.
- Pulsos como en la spec, en el shader de la cinta (D y el boost de cada muestra en `UV2`). La fase (25·t) va módulo una vuelta (`WingTrailRibbon.PulsePhase`): da lo mismo y el shader no pierde precisión en carreras largas. `WingTrailRibbon.Pulse` repite la fórmula del shader para los tests.
- Con el piloto automático no hay boost: los pulsos solo se vieron jugando, el usuario. Rendimiento sin volver a medir (solo cambia el shader).

## Cabinas 3D · morros: etapa 1, Blender

(spec `docs/cabinas-3d-4-morros.md` v1.0, rama `feature/cockpit-noses`; la versión sube en la etapa 2): hecha y validada por el usuario mirando las capturas y el `.blend`. Para el jugador, en cabina desaparece el morro propio de cada cabina (la copia del casco está en el modelo, pero oculta hasta la etapa 2), con sus luces; VECTOR sin viga central, BLADE con el cristal HUD más alto y HAMMER sin la rejilla del parabrisas por fuera.

- Los tres `hull_<nave>.py` tienen `build_hull(out)` y solo ejecutan `main()` lanzados directamente: las cabinas los importan. Los `.glb` de VECTOR y BLADE salen idénticos byte a byte. **Cambiar un casco obliga a volver a ejecutar su cabina.**
- `lib/nose_copy.py`: corte, quitar piezas y mover al ojo sobre las sopas del `Builder`, antes de Blender (sin bisección de Blender); las piezas cortadas no se tapan, porque el corte queda 30 cm detrás del ojo. Objetos `Nose_` + su nombre en el `.glb` del casco (también los juntados por zona y material, p. ej. `Nose_Fuselage_M_Carbon`; la sonda de BLADE es `Nose_Nose_Pitot`). Entrada `nose` en el manifiesto de cada cabina (piezas, nombre en el casco, material, si es viva, caja); los barrotes de BLADE, enteros, en `nose.frame`.
- **Trampa ya resuelta**: los materiales del casco se llaman a veces igual que los de la cabina (`M_Paint`, `M_Dark`…) y Blender los renombraría a `.001`; además `Cockpit3DView` aplica reglas por nombre. Dentro de la cabina llevan el prefijo `Hull_` (también las imágenes). Godot saca sus texturas con un número cuando el archivo se llama igual (`cockpit_vector_T_Carbon_color_14.png`).
- **Decisión del usuario, cambia la spec 3 y 4**: como la cúpula y la cabina de grúa del casco son más bajas que las cabinas, en el mismo espacio el casco tapa el salpicadero de BLADE y HAMMER (suelo de la cúpula, barrotes, lomo) a centímetros del ojo. La maqueta no lo tiene porque pinta la cabina encima del casco. En la etapa 2 la copia se pinta **en una pasada propia detrás de la cabina**, con la misma cámara y luces. Las capturas `<nave>_eye_new.png` van así (dos capas juntadas); `_eye_new_depth.png`, en el mismo espacio.
- HAMMER sin `Guard_*`: su techo sin extras baja de 1,084 a **1,055** (alto 1,575), en el script y en su test. El manifiesto del casco gana `builtPieces` (todas las piezas con nombre, también las juntadas) para poder comprobarlo. VECTOR gana `zones` (sin `Halo`) y BLADE `combinerCenterY` (−0,026).
- Medido: la copia suma 9.196 triángulos en VECTOR (cabina 46.720), 16.647 en BLADE (79.371) y 30.438 en HAMMER (66.848). Puntas: VECTOR (0; −0,80; −3,05), BLADE −4,75 y sonda −5,30, HAMMER cara −2,57 y defensa −2,77. Dos ejecuciones, mismo `.glb`.
- Godot, lo mínimo: `Led_Nose_*` y `Led_Canard_*` fuera de los contratos y del parpadeo (VECTOR 9 luces, BLADE 8, HAMMER 9); `CockpitManifest.Nose` y `Cockpit3DView.HideHullCopy`, que se quita en la etapa 2. Sin comprobar a propósito que el script falla con una pieza detrás del corte.

## Cabinas 3D · morros: etapa 2, Godot

(spec `docs/cabinas-3d-4-morros.md` v1.0, rama `feature/cockpit-noses`, versión **0.27.1**): hecha, con tests de la lógica pura y validada por el usuario. Cierra la spec. Sustituye a lo que las secciones anteriores dicen del ojo de las tres cabinas (VECTOR (0; 0,55; −1,2), BLADE 0,42 y HAMMER 0,87, los dos a z −1,2), de sus morros propios y de sus `Led_Nose_*` / `Led_Canard_*`, y de `HideHullCopy` de la etapa 1.

- Ojo de la tabla 3.3 en `CockpitFraming.Eye`, que ya iba en coordenadas del casco: VECTOR (0; 0,80; −0,95), BLADE (0; 0,37; −0,45), HAMMER (0; 0,805; −1,03); con la nave a 2 m de la pista, 2,80 / 2,37 / 2,805 m. Las alturas de la spec son las de la maqueta (levitación 0,65 / 0,75).
- **Pasada de la copia** (decisión del usuario, etapa 1): `Cockpit3DView` tiene un segundo `SubViewport` con el mismo mundo (`World3D = FindWorld3D()` del primero) y una cámara que copia la de la cabina y solo ve la capa 20 (`NoseLayer`); su imagen va debajo de la de la cabina. La copia no da sombra y la luz principal de la cabina no la toca.
- **Pintura, daño y luces**: `HullNoseCopy` (la crea la cabina) y `ShipHull3D.SetNoseCopy` (se lo pasa `Player` tras crear la cabina y tras F10; solo si la copia es de ese casco). Las luces y las calcomanías comparten el material del casco (`HullNoseCopyRules.SharesMaterial`); el resto lleva una copia, rehecha al cargar y al cambiar de pintura, con su propia pasada del daño (sus ejes: el ojo + la inversa de la raíz del modelo) que recibe los mismos parámetros. Comprobado con una sonda en las tres: mismos materiales pieza a pieza tras cambiar de pintura y con daño 3 y roces delante.
- **Se aparta de la spec 4.3** (validado por el usuario): con las luces de la cabina la copia salía entre 4 y 8 veces más oscura que el casco en persecución, y bajar reflejos no lo arregla. Se ilumina como el casco y como en la maqueta: `ShipHull3D` pone un `HullLightRig` en la capa de la copia, colgado del modelo de la cabina, y la cámara de la pasada lleva una copia del entorno de la carrera (sin tonemap). Reflejos × 1 (`Cockpit3DScene.NoseReflections`). Las omni de la cabina (boost, daño, chispas) sí la tocan.
- **Decisión del usuario, cambia la spec 3.2 y el casco**: los barrotes de BLADE, solo por detrás del arco de la cúpula (z −1,15), dentro y fuera (`nose_copy.clip_back` en `hull_blade.py`); la parte de delante, donde convergen, tapaba la vista al pilotar. Casco de 32.148 a 31.836 triángulos. En el `.glb` del casco van juntos en `Canopy_M_Gunmetal`: el manifiesto de la cabina los apunta ahí.
- El retro (`efectos-6`) no se ve en cabina porque `Spaceship` oculta las toberas en esa vista: la copia no tapa nada nuevo. Los puntos blancos sobre el morro de BLADE salen igual sin la copia (y en la maqueta).
- Medido conduciendo en cabina 10 s con y sin la pasada: a 144 Hz, 6,94 ms en las tres con y sin ella; sin vsync, de 2,46 a 2,63 ms (VECTOR), de 3,04 a 3,17 (BLADE) y de 2,52 a 2,80 (HAMMER). Frames lentos sueltos (20–36 ms) igual con y sin ella. No se ha probado en un PC flojo.
- Para sondas: `Player` cambia de cámara en `_UnhandledKeyInput`, así que hay que mandar la tecla C (`InputEventKey`), no la acción; `FindChildren` busca por la clase de Godot, no por la de C#.

## Luces de la nave: etapa 0, inventario

(spec `docs/efectos-8-luces.md` v1.2, rama `feature/fx-lights`): informe hecho y validado por el usuario, sin cambios en el código. La spec pasa a la v1.2 antes de empezar (es la 8: toberas 6, estelas 7; las maquetas en `designs/`).

- **Decisiones del usuario**: suelo de pista y túnel fuera (7.2): la luz en pista y los faros se dejan preparados, en una **capa propia libre (la 2)**, hasta la spec del suelo. **Sombra de contacto aplazada** a esa spec (no hay suelo ni brillo de levitación sobre los que se vea); las siluetas sí salen en la etapa 1. **Retro a 45° hacia arriba** en el casco y en la cabina (`Retro_*_Point` a (0; 1; −1)), más discreto en cabina; si la boca no cuadra con el chorro, se propone el ajuste con capturas. Trampilla de BLADE también en la copia del morro.
- **Lo encontrado**: la pista y el túnel son **solo líneas** *unshaded*, en la capa 1 con todo lo demás. Capas usadas: 1, 11 (tu casco), 12 (rivales, compartida) y 20 (copia del morro). Cada pieza viva ya tiene material propio por nave (`ShipHull3D` duplica al cargar y guarda la base del manifiesto); la copia del morro comparte el de las luces. Los tipos irán en el **manifiesto** (tipo, centro y dirección hacia fuera, que hoy no lleva). Parpadeo de hoy: `Spaceship.ShowEdgeFlicker` → `ShipHull3D.ShowLightFlicker` (× 0,2).
- **Entradas**: `ThrusterInput` ya lleva freno, derrape, boost, velocidad, punta y daño (0 en TIME TRIAL), para ti y los rivales; el giro suavizado τ 0,12 es `ThrusterState.Steer`; `P`, `bt`, `R` en `ThrusterState`. Salida: `StartSequence.LightsOn` / `Started` y `ReadySequence`. Altura: `ShipVertical.Height` − superficie − levitación.
- **Para la etapa 3**: los colores del retro son comunes (`ThrusterFxSettings`): HAMMER naranja pide pasarlos al perfil. Los chorros cuelgan de `ThrusterFlames`, oculto entero en cabina: hay que separar su visibilidad. En cabina la copia del morro se pinta encima del mundo y tapa la parte del chorro sobre el morro. Chispas: se reutiliza `SparkField` con una entrada nueva y color fijo.
- Rendimiento previsto: Forward+ sin límite por objeto y 512 elementos de luz por vista; unas 70 omni y 20 focos con 8 naves. Se mide en la etapa 3.

## Luces de la nave: etapa 1, Blender

(spec `docs/efectos-8-luces.md` v1.2, rama `feature/fx-lights`; la versión sube en la etapa 4): hecha, con tests de los manifiestos y validada por el usuario mirando las capturas. Faros (VECTOR visera, BLADE rendijas, HAMMER faros redondos sobre la defensa), freno en «=» de BLADE, freno central de HAMMER, toberas de retro en el morro y siluetas, en `art/blender/lib/lamps.py`; las tres cabinas, regeneradas (su copia del morro lleva los faros y el retro).

- **Se aparta de la maqueta, validado**: las ranuras del retro de BLADE van a (±0,30; −2,60), entre las placas de blindaje 0 y 1: en (±0,35; −2,30) quedaban debajo de la placa 1, también en la maqueta. La trampilla lleva `M_RetroFlap` (el de la maqueta), no el del blindaje: Godot solo pinta las placas de su contrato. Cañón del retro de HAMMER como la maqueta (0,09 en la boca, 0,085 detrás; la spec lo dice al revés), abierto por delante y con tapa detrás; se mete 2–5 cm en el costado del morro, como en la maqueta.
- Contratos: VECTOR 50 piezas, BLADE 51, HAMMER 78; vacíos `Spot_Head_*`, `Retro_*`, `Retro_*_Point` (con `forward` (0; 1; −1) normalizado, el retro a 45°) y, en BLADE, `Retro_*_FlapHinge` (`HullContract.LampEmpties`, `LampPieces`). La trampilla lleva el origen en la bisagra. El manifiesto gana el centro de cada luz (`center`, para los halos de la etapa 2) y `shadow` (imagen, píxeles, tamaño, centro, fila 0 en el morro). Las tomas dorsales de VECTOR llevan la pintura y el perlado del casco (`ShipHull3D`).
- Silueta rasterizada con numpy desde las sopas (sin render), ×4 y reducida, con desenfoque gaussiano σ 7 px; BLADE sin la sonda.
- Hasta la etapa 2, en el juego los faros van a su intensidad de partida (6–7) y el freno nuevo de BLADE y HAMMER, rojo fijo a tope.
- Comprobado: dos ejecuciones dan los mismos `.glb`, manifiestos y siluetas; Godot importa y una carrera sin ventana carga las tres naves sin errores. Copia del morro: VECTOR 10.184 triángulos, BLADE 22.331, HAMMER 34.326. No se ha visto en el juego con glow.

## Luces de la nave: etapa 2, pilotos, halos, freno y giro

(spec `docs/efectos-8-luces.md` v1.2, rama `feature/fx-lights`): hecha, con tests de la lógica pura y validada por el usuario jugando, con los valores de la spec. Tú y los rivales; el fantasma, el menú y el holograma, como antes.

- Tipos de las luces en el manifiesto (`lights`: tipo y dirección del halo, desde `lamps.LIGHT_TYPES`); el lado sale de la x del centro de la pieza. Las toberas no están (son de `efectos-6`); las bocas del retro y los faros, con su intensidad de partida hasta la etapa 3.
- El parpadeo con daño de siempre (× 0,2) pasa a ser un factor más del estado de las luces (`ShipHull3D.ShowLightFlicker` → `HullLights.SetFlicker`) hasta que la etapa 4 lo sustituya. La anticolisión y las balizas siguen con su lógica: el estado lee su intensidad del material y solo les pone el halo. La pintura de VECTOR pasa su color de partida (`SetBaseColor`).
- Halo: cuadrado de cara a la cámara en un `MultiMesh` por nave, en suma, que lee la profundidad; se acerca 8 cm a la cámara para que la pieza no lo corte. Opacidad × BLOOM × la opacidad del casco atravesable.
- **Trampa ya resuelta**: escribir los materiales y el búfer de los halos en cada frame costaba ~0,8 ms por frame con 8 naves. Solo se escribe lo que cambia más de un 1 %. Medido sin vsync, 4 carreras con y 4 sin luces: media de 2,15–2,68 ms frente a 2,26–2,48, dentro del ruido; sin frames lentos.
- Comprobado con capturas en RACE con VECTOR (parrilla, frenando, girando). Boost, BLADE, HAMMER y rivales, el usuario jugando.

## Luces de la nave: etapa 3, faros, retro y luz en pista

(spec `docs/efectos-8-luces.md` v1.2, rama `feature/fx-lights`): hecha, con tests de la lógica pura y validada por el usuario jugando, con los valores de la spec. Sin sombra ni suelo que reciba luz (v1.2: van con la spec del suelo).

- **Retro** (cambia `efectos-6`): los chorros salen de `Retro_*_Point` a 45° hacia arriba, escalados por nave (`ThrusterShape.Retro`: `RetroJetShape` con ancho, alto y colores; HAMMER naranja); se quitan los puntos viejos del perfil y los colores comunes de `ThrusterFxSettings`. **En cabina se ven** tus chorros a la mitad (`RetroCockpit` 0,5): las toberas siguen visibles con `ThrusterFlames.CockpitView`, que oculta la llama, el calor y sus luces. Boca 0,15 + 4·R, luz ER × 2·R en la capa del casco, trampilla de BLADE en el casco y en la copia del morro.
- **Se aparta de la spec**: la prueba 9 pide la trampilla abierta del todo con R = 0,5, pero la fórmula (mín(1; 1,4·R), también la de la maqueta) la abre del todo desde R ≈ 0,71; se sigue la fórmula.
- Faros: focos por nave (HAMMER, 4 con los de trabajo, cuyas lentes van × 1,6) y haz visible, que se apaga con la cámara dentro del cono, a la mitad en cabina y con BLOOM a 0. Luz de freno sobre el casco detrás del freno nuevo (VECTOR, del medio de sus pilotos). Luz en pista y focos, preparados en la capa 2 (`ShipWorldLights.TrackLightLayer`, vacía): sus intensidades de la maqueta pasan a Godot con `TrackEnergyScale` y `SpotEnergyScale`, puestas a ojo sin poder verlas.
- **Trampas ya resueltas**: los nodos de los vacíos del `.glb` van en los ejes de Blender (la rotación de la raíz está encima): `ShipHull3D.EmptyPosition` lee ahora las posiciones del manifiesto, que van en los ejes de la nave (nadie más lo usaba). La bisagra de la trampilla en la copia del morro sale de lo que se ha movido su caja respecto a la del casco, cuyo origen es la bisagra.
- Medido sin vsync, 4 carreras con y 4 sin luces: media de 2,15–2,94 ms frente a 2,02–2,28 (unos 0,4 ms), sin frames lentos y con peores frames parecidos; la diferencia no se pudo atribuir a la luz en pista ni al haz (el ruido es del mismo tamaño). Sin medir en la salida con los 8 ni en un túnel.
- Comprobado con capturas en RACE con las tres naves frenando (persecución, cabina y orbital), con los récords, fantasmas y ajustes del usuario apartados y devueltos.

## Luces de la nave: etapa 4, daño

(spec `docs/efectos-8-luces.md` v1.2, rama `feature/fx-lights`, versión **0.28.0**): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec (sin la sombra ni el suelo que reciba luz, que van con la spec del suelo).

- **Decisión del usuario**: **sin encendido en parrilla** (sección 10 de la v1.1: potencia con el semáforo, arranque y golpe en el GO). Se hizo y se quitó; borrado de la spec, que renumera sus secciones.
- Parpadeo con daño nuevo (sustituye al de los cascos, × 0,2, que ya no actúa con las luces de la nave; las cabinas siguen con el suyo): apagones por nivel que vuelven tartamudeando en ese mismo paso, zumbido desde el nivel 2, chispa al volver desde el 2 y, en el 3, el 30 % de las que titilan muertas (hash fijo de la luz y de la nave: el jugador 0, cada rival su número + 1), que reviven a ratos con chispa. Solo RACE. El daño medio baja la luz en pista de su lado, la luz de freno sobre el casco y los faros.
- Chispas: las de los choques (`SparkField`, con su color por edad y PARTICLES), 3 por suceso con la velocidad de la nave; `HullLights` las junta en el mundo (máximo 32 pendientes) y `Main` las suelta.
- Atravesable tras recolocar: sin luz en pista, luz de freno sobre el casco ni faros. Holograma: luces realzadas y fijas. Recolocar borra apagones y chispas; las muertas siguen.
- Medido sin vsync: media de 2,37–2,71 ms, como en la etapa 3, sin frames lentos. El daño, el usuario jugando (no se puede forzar desde una sonda de GDScript).

## Luces de la nave: retoque de las bombillas

(decisión del usuario tras la etapa 4, cambia la spec 5.2): las bombillas de posición (aletas de VECTOR, morro y puntas de BLADE, aletas de HAMMER) llevan un brillo concentrado en vez del halo difuminado: 1,6 × el diámetro de la bombilla (`BulbHalo`, grupo **Luces**), centrado en ella. El radio sale del manifiesto (`bulb` en `lights`, desde `lamps.LIGHT_TYPES`). Las demás luces puntuales, los faros incluidos, siguen con su halo. Comprobado con capturas en las tres naves.

## Visión túnel: etapa 1, túnel

(spec `docs/efectos-9-vision-tunel.md` v1.2, rama `feature/fx-tunnel-vision`, versión **0.29.0**): hecha, con tests de la lógica pura y validada por el usuario jugando.

- **`efectos-velocidad` no estaba hecha**: la spec 9 daba por existente el túnel «de hoy»; se rehízo (v1.1) para crearlo entero, en dos etapas (decisión del usuario). Sigue fuera de `efectos-velocidad`: FOV +14°, partículas y chispas de las toberas.
- **Decisión del usuario** (v1.2): en cabina el túnel es **solo de fuera**, por el parabrisas; marco, pantallas, cristal y HUD, nítidos. Sin la máscara de la maqueta: basta el orden de capas. **Capas nuevas**: túnel 1, cabina 3D 2 (antes 0), HUD 3 (antes 1).
- **Se aparta de la spec** (copiado de la maqueta): intensidad suavizada 0,12 s; halo × mín(1, I / 0,45); viñeta y halo aplicados en lineal (aprox. gamma 2,2) porque en la maqueta van antes del tonemap. `b` es el de la cámara (`BoostCameraEffect.Amount`, lineal). TUNNEL VISION sale de COMING SOON y la vista previa oscurece los bordes (solo viñeta). Un `settings.json` sin `tunnelVision` avisa en consola y usa el 100 %.
- Medido sin vsync, 3 carreras por cámara contra el commit anterior: en persecución, media +0,2–0,8 ms; en cabina, dentro del ruido; ningún frame de más de 16,7 ms y peores frames parecidos (9–14,6 ms frente a 8–17).
- **Trampa**: desde una sonda, la C no llega como `InputEventAction` (el `Player` la lee en `_UnhandledKeyInput`): hay que mandar un `InputEventKey`. El boost no se vio en capturas (el piloto no lo usa): lo validó el usuario jugando.

## Visión túnel: etapa 2, cono de vapor

(spec `docs/efectos-9-vision-tunel.md` v1.3, misma rama y versión **0.29.0**): hecha, con tests de la lógica pura; aspecto validado por el usuario.

- **Decisión del usuario**: las líneas de velocidad 3D llegaron a estar en el juego (sin commit) y no gustaron; se sustituyen por un cono de vapor sutil (maqueta `designs/efectos-cono-sonico.html`, A · VAPOR). Descartados: onda de choque, bruma en pantalla y el anillo del estallido. Las líneas de aire del rebufo no cambian.
- **Se aparta de la maqueta**: opacidad 0,03 en cabina y 0,24 en persecución (0,10 y 0,17 allí); en persecución se deshace más atrás, y lo más alto de la campana va al 80 % del radio (con el 60 % se perdía contra el horizonte).
- Medido sin vsync a 1080p, 3 carreras de 45 s por cámara contra el commit anterior: persecución, media igual (3,12 ms frente a 3,13), peor frame 26–29 ms frente a 22–24; cabina, +0,17 ms (dentro del ruido), peor 21–28 frente a 17–33. Frames de más de 16,7 ms: 14 en 6 carreras, los mismos que antes. En otras 3 parejas en persecución, los picos salen repartidos en las dos versiones y ninguno al entrar el cono. Sin medir con boost, BLADE ni HAMMER.
- **Trampas**: el color de `Palette` va al shader con `SrgbToLinear` (sin convertir, niebla gris). Mallas siempre puestas: con opacidad 0 el shader las encoge a un punto. El ruido se repite cada 256 celdas, y el recorrido da la vuelta en 2560 para que no salte.

## Visión túnel: cono de vapor en los rivales

(spec `docs/efectos-9-vision-tunel.md`, 5.1, misma rama y versión **0.29.0**): hecha, con tests de la lógica pura; validada por el usuario.

- **Decisión del usuario**: los rivales también lo llevan, bastante sutil, por velocidad como el jugador. Opacidad 0,20 (con 0,12 no se distinguía) y fundido cerca de la cámara (invisible a 6 m, completo a 18 m) para no tapar un adelantamiento. Un solo shader para todos los conos (`SonicConeView.SharedShader`).
- Medido como la etapa 2, contra el commit anterior (cono solo en el jugador): media 3,17 ms frente a 3,07 en persecución y 3,50 frente a 3,43 en cabina (dentro del ruido); frames de más de 16,7 ms, 13 frente a 17; peor frame 27–32 ms frente a 27–29 en persecución y 23–27 frente a 27–32 en cabina. Sin forzar los 7 juntos ni medir con BLADE y HAMMER. Los picos de 23–32 ms ya salían sin cono de rivales; causa sin buscar.

## Sonido: motor sintético 5-B (specs 1, 1b y 1c)

(specs `docs/sonido-1-motor-vector.md`, `docs/sonido-1b-motores-sinteticos.md` y `docs/sonido-1c-motor-5b.md`, rama `feature/engine-vector`, versión **0.30.0**): hecho, con tests de la lógica pura y validado por el usuario jugando. Primer sonido del juego. Un solo commit: la spec 1 y la 1b no llegaron a commitearse por separado.

- **Spec 1** (motor granular con WAV): se hizo la etapa 1 y no gustó el sonido (decisión del usuario). **Spec 1b**: sintetizador portado de la maqueta `designs/sonido-motor-sintetico.html` con 25 combos y un selector de depuración; el usuario eligió el **5-B** (AFTERBURNER + ANTIGRAV). **Spec 1c**: 5-B fijo; borrados el selector, los otros 8 motores, el motor granular, los WAV y su zip.
- **Se aparta de las specs** (decisiones del usuario): motor avión al **60 %** (no 120 %: AFTERBURNER es casi todo ruido y ensuciaba el espectro) y silbido al **50 %**. Rivales hechos en esta misma spec (etapa 3 de la 1b) con volumen **× 4,8** en el bus `EngineRivals` y enteros hasta **10 m** (luego 10 / d); con los valores de la maqueta (≈ 5,7 / d) casi no se oían. Compresor en `EngineRivals` (−10 dB, ratio 4) y Master con compresor **−6 dB, ratio 2** y limitador a −0,5 dB: el compresor de Godot aprieta mucho más que el de WebAudio, y con −12 dB y ratio 3 dejaba la mezcla en −14/−15 dB; sin compresor en rivales, en grupo llegaban a +8,6 dB y recortaban («acoplamiento»). Selector en F3 (F9 es el panel de ajuste); ya no existe. AFTERBURNER con ganancia 0,85 (la de la maqueta; la tabla de la 1b dice 1,0).
- Medido (Release, sin Godot): tu nave 0,17 ms por frame, los 7 rivales 0,5 ms de media, sin basura. Picos en grupo con lo final: Master −6,1 dB, sin cortes del generador. Los picos de 3–8 ms del banco de pruebas eran ruido del sistema y la recompilación del propio banco.
- **Trampas**: Godot 4.7 importa los WAV en QOA (`compress/mode=2`); para leer `AudioStreamWav.Data` hay que ponerlo a 0. El generador se arranca en el primer `_Process`, no en `_Ready` (mientras se monta la escena el búfer se vacía). Si el juego se cierra con la carrera cargada, Godot avisa de playbacks del generador sin liberar; saliendo al menú, no. La velocidad de la cámara para el Doppler se mide en `_PhysicsProcess` (por frame, con más fps que pasos de física, da saltos). Los bucles de audio llevan `AggressiveOptimization` para que .NET no los recompile a media carrera. Las lecturas de pico de Master en `--headless` no cuadran con lo que le entra: fiarse de los demás buses.

## Sonido 2: soltar gas y frenar, con bola de fuego en el petardeo (specs 2 y 2b)

(specs `docs/sonido-2-gas-freno.md` y `docs/sonido-2b-petardeo-bola-fuego.md`, rama `feature/audio-gas-brake`, versión **0.31.0**): hecho en tres etapas, con tests de la lógica pura y validado por el usuario jugando. Solo tu nave.

- **Eventos** (`GasBrakeEvents`, puro): avanzan en el `_Process` del `Player` con las entradas guardadas del último paso de física (`FeedThrusters` corre en `_PhysicsProcess`); el sintetizador y la bola de fuego leen lo mismo en el mismo frame. Como mucho un golpe por frame. El sonido va hasta 0,1 s por detrás de la imagen (el búfer del generador).
- **Se aparta de las specs** (decisiones del usuario):
  - Los efectos visuales de la spec 2 (sección 6: fogonazo, vapor del soplido, brillo magnético y franja de cabina) se hicieron, no convencieron y se descartaron sin commitear. La etapa 3 pasó a ser la spec 2b (bola de fuego, destello y reflejo por golpe), en la misma rama y con la minor de la spec 2. Sin `mi` en los eventos.
  - El golpe del petardeo con el seno de 110–260 Hz (spec 2, 4.2) sonaba a tambor: ahora es ruido de postquemador (cuerpo de ruido marrón en banda a 2·pf, saturado, τ 0,04 s; chasquido agudo de ruido blanco, τ 6 ms; chisporroteo de impulsos al azar mientras se apaga). El seno queda en el Inspector a 0 (`SynthPopTone`, 0,8 = el de antes).
  - Reflejo en la pista: ganancia **0,25** (no 0,9) y mancha suave (1 − d²)², sin el centro del destello: se veía como un foco.
  - El reflejo sigue en la pista también en las crestas (Y de la superficie bajo la nave), sin el apaño que permitía la spec.
- Medido (Release, sin Godot): el sintetizador con petardeo, soplido y freno, 0,14 ms de media y 0,34 ms el peor por frame, sin basura. En Godot con el piloto y el petardeo forzado (894 golpes en 30 s, 4 bolas o más vivas en dos tercios de los frames): ningún frame de más de 20 ms, peor 16,5 ms, igual que sin efectos.
- **Trampas**: `_UnhandledKeyInput` (la tecla C de la cámara) no recibe `InputEventAction`: una sonda tiene que mandar un `InputEventKey`. El piloto suelta y pisa el gas a pulsos: con él activado el petardeo suena casi continuo (no representa a una persona). Los colores de la bola y el reflejo van en lineal, como en la maqueta (three.js), sin `source_color`.

## Sonido: revolucionar parado

(sin spec, a petición del usuario; adelanta parte de «arranque en parrilla» de `docs/sonido-1c-motor-5b.md`, 7; rama `feature/audio-gas-brake`, sin subir versión): hecho, con tests de la lógica pura y validado por el usuario jugando. Solo tu nave.

- `FreeRevSettings` + `FreeRevMath` (puros): vueltas propias que suben con W (τ 0,3 s) y bajan sin él (τ 0,6 s); los dos motores suenan con la velocidad de las vueltas (a fondo, el 60 % de la punta) si es mayor que la real. Se funden con la velocidad del 5 % al 15 % de la punta. El resto de capas sigue con la velocidad real. A 0 al recolocar.
- Se oye sobre todo en la cuenta atrás de RACE (W ya llegaba al motor con la nave quieta). Al salir a fondo en el GO, el tono baja un poco hasta que la velocidad lo alcanza (como soltar el embrague); aceptado así.
- Parado no petardea al soltar: el petardeo pide más de 0,35 de la punta real.
- **Quitado** con `docs/sonido-3-motores-naves.md` (etapa 1, decisión del usuario): el núcleo nuevo no tiene vueltas; parado suena el núcleo en reposo y el arranque lo hará el golpe al retomar (etapa 3).

## Sonido 3: motores de naves, etapas 1 y 2 (núcleo y capas)

(spec `docs/sonido-3-motores-naves.md`, maqueta `designs/sonido-motores-naves.html`, rama `feature/audio-gas-brake`, sin subir versión hasta la etapa 4): hechas en un solo commit, con tests de la lógica pura y validadas por el usuario jugando. Solo tu nave; los rivales siguen con el 5-B hasta la etapa 4.

- Inventario (etapa 0) sin sorpresas: la tabla de válvulas de la spec coincide con la semilla de la maqueta. La spec cita `design/motores-naves-soplos.md`, que no existe. Juego solo para PC: no se mide en Android.
- **Decisiones del usuario**: fuera «revolucionar parado» (arriba); el freno se queda el del juego, no el de la maqueta (allí el aire va × 0,8 con otra saturación y sin temblor, y el magnético × 1,6). Decididas sin objeción, para la etapa 3: si el boost se pulsa sin gas, gana su golpe (en la maqueta el golpe normal lo machaca en el mismo frame); el filtro del golpe va hacia el valor que tenía el del núcleo al disparar, como la maqueta. Umbrales escalados por la punta de cada nave, salvo los 5 y 60 km/h del golpe.
- **Se aparta de la spec** (manda la maqueta): chisporroteo del propulsor con amplitud al azar hasta ±1 o ±0,35, no fija; propulsor desde 290 km/h (el resumen dice 300). El rugido grave no se aclara con la velocidad (la spec deja ignorarlo). El soplo, el soplido del boost y las capas llevan cada uno su generador de ruido.
- Sin filtros de cabina generales: el petardeo, el soplido y el freno suenan en cabina más abiertos que antes. Master del núcleo en 1 (el usuario no pidió otro).
- Medido (Release, sin Godot, todo sonando): 0,14–0,16 ms de media por frame, peor 0,36–0,41 ms, sin basura (antes 0,14 ms sin las capas nuevas). Con boost en punta, petardeo y freno a la vez la salida llega a −0,4 dB y la satura el tanh.
- **Trampas**: con F10 (panel de ajuste) el núcleo se quedaba en la nave del menú y las tres sonaban igual; ahora el `Player` le pasa el de la nave del panel (`EngineSynthView.SetCore`).

## Sonido 3: motores de naves, etapa 3 (soltar, válvula y golpe al retomar)

(spec `docs/sonido-3-motores-naves.md`, secciones 6 y 7, rama `feature/audio-gas-brake`): hecha, con tests de la lógica pura y validada por el usuario jugando. Solo tu nave.

- Petardeo «pujj» en lugar del de ruido de postquemador (fuera sus ajustes y el tono `pf` que sorteaban los eventos); soplido al soltar × 0,4; válvula de descarga por nave, con su propio interruptor (salta al soltar aunque el soplido esté apagado, como en la maqueta); golpe al retomar con su pop y dos bolas de fuego (`AfterfireFx.Spawn`). La lógica del golpe (`GasKick`) lleva su propio gas suavizado por frame, aparte del sintetizador.
- **Decisiones del usuario**: golpe mucho más fuerte, `kv` **3** (la spec, 1); petardeo más fuerte y más grave, volumen **× 2,5** y frecuencias **× 0,6** (el «puj» arranca en 420–660 Hz y se cierra en 132 Hz), también en el pop del golpe.
- Medido (Release, sin Godot): golpe en su pico unos 7 dB por encima del motor; más `kv` apenas suma porque la salida ya llega a 0 dB y la satura el tanh. Caso exagerado (petardeo cada 7 frames, golpe y válvula cada 3 s, todas las capas y freno): 0,26–0,29 ms de media por frame, peor 0,74–1 ms, sin basura.
- **Trampas**: la voz del «pujj» se quita en el primer bloque que empieza pasados 0,7 s. Al quitar el sorteo del tono, los golpes del petardeo caen en otros frames con la misma semilla.

## Sonido 3: motores de naves, etapa 4 (rivales y limpieza)

(spec `docs/sonido-3-motores-naves.md`, sección 9, rama `feature/audio-gas-brake`): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec 3. Versión 0.31.1.

- Cada rival suena con el núcleo de su nave (`CoreCatalog.For` desde `RivalShip`), con el tono y el filtro de la receta de tu nave (el mismo objeto, `Player.SoundRecipe`) y el empuje en lugar del thruster. Fuera el 5-B: `SynthCatalog`, `SynthEngine` y las capas y ajustes de `SynthMix`; `SynthMath` pasa a su archivo.
- **Decisiones del usuario**:
  - Rivales: volumen **× 1,4** y alcance **5 m** (antes × 4,8 y 10 m, puestos para el 5-B). Volumen de conjunto `RivalVoiceGroup`: el grupo suena como el más fuerte, no como la suma (cada uno × más fuerte / √Σ²). Ralentí en segundo plano: un rival parado, a la mitad hasta el 30 % de su punta.
  - Empuje, aire y turbina de tu nave **a la mitad** (0,3, 0,25 y 0,3); el empuje de los rivales también (0,075·g).
  - **Difuminado en punta de todo lo continuo** (núcleo, rugido, empuje, aire, turbina y propulsor, también en los rivales): del 90 % de la punta a la punta, hasta la mitad; el boost lo quita mientras dura. Sustituye al del núcleo de la spec (de 370 km/h al 53 %). Los eventos y la capa del boost no bajan.
  - Con el piloto de F7, sin petardeos al soltar ni válvula (suenan sin parar).
- Medido (banco con la parrilla real y la cámara de persecución): con el 5-B los rivales en parrilla iban unos 17 dB por encima de tu motor; ahora, unos 10 dB por debajo, y un rival que adelanta a 4 m, 2–3 dB por encima. Coste de 7 rivales: 0,25 ms por frame (0,59 con el 5-B), peor bloque 0,19 ms, sin basura.
- **Trampas**: igualar la energía o la sonoridad ponderada con el 5-B no sirve, porque el núcleo, casi tonal, destaca mucho más con la misma energía y ocho casi al unísono baten. El siseo del empuje apenas tenía energía pero era lo que más se notaba (900–2300 Hz).

## Sonido 4: etapa 1, núcleo 2 antigravedad y salida como la maqueta

(spec `docs/sonido-4-nucleo2-firma.md`, sección 2, maqueta `designs/sonido-nucleo2-firma.html`, rama `feature/audio-core2-signature`, sin subir versión hasta la etapa 3): hecha, con tests de la lógica pura y validada por el usuario jugando. Solo tu nave.

- Núcleo 2 (`AntiGravCore`) con la voz de cada nave (VECTOR K1, BLADE K2, HAMMER K3) y el freno pisado como entrada nueva (`EngineSynth.Brake`). Sigue el objetivo de tono del núcleo, suavizado una vez, como la maqueta (la spec lo suavizaba dos veces).
- **Decisiones del usuario: que suene exactamente como la maqueta.** Se midió la maqueta en el navegador, capa a capa, contra el C#, y difería en la salida, no en la síntesis:
  - Fuera el `tanh` de la salida de tu nave (le quitaba 1,5–2,5 dB al núcleo 2, que va a golpes). Los picos de más de 1 los recoge el limitador de Master.
  - Estéreo: dos `EngineSynth`, uno por canal, con los mismos cálculos y distintos ruidos (en la maqueta cada ruido es distinto en cada canal; tonos, chisporroteo y sorteos de los golpes, iguales). El canal 0 conserva las semillas del mono.
  - El compresor de la maqueta en C# a la salida (`BrowserCompressor`: curva estática de Chromium, knee 30 dB, makeup +0,59 dB; ataque y relajación aproximados), y el compresor de Master desactivado (solo el limitador).
  - Volúmenes de la maqueta: fuera las decisiones de `sonido-2` y `sonido-3` (golpe ×3, petardeo ×2,5 y tono ×0,6, empuje, aire y turbina a la mitad). Difuminado en punta como la maqueta: solo el núcleo, de 370 km/h al 53 %, sin que lo quite el boost; los rivales siguen con el suyo («Rival Fade» en el Inspector).
  - Después, de oído: núcleo al **30 %**, aire **0,2** y turbina **0,25**.
- Medido (Release, sin Godot): con todo igual que la maqueta, cada capa y la mezcla a menos de 0,5 dB de la maqueta en las tres naves (0,8 dB el núcleo 2 de HAMMER sin gas); el compresor, a menos de 0,07 dB de Chromium con ruido. Coste de tu nave con dos canales y compresor: 0,3–0,43 ms de media por frame, peor 1,4 ms (antes 0,2 y 0,7), sin basura. Picos de hasta +7 dB cuando coinciden golpe y petardeo.
- **Trampas**: el `AnalyserNode` de Web Audio suma los canales a mono; con canales distintos, lo medido tras el compresor salía 3 dB más bajo y parecía que comprimía siempre. El compresor de Godot (sin knee ni makeup) con los números de la maqueta aprieta mucho más que el de Chromium. El navegador integrado no ejecuta páginas abiertas como archivo: hace falta un servidor local.

## Sonido 4: etapa 2, golpe al retomar el gas

(spec `docs/sonido-4-nucleo2-firma.md`, sección 3): hecha, con tests de la lógica pura y validada por el usuario jugando.

- `KickVoice`: pico `KickPeak · kv` (5) desde `KickFrom` (40 %), tono final × (1 + `KickEnd`), eco agudo y la espera `Duck`, que el sintetizador pasa al núcleo 2 (`AntiGravCore.Block`, en rampa por muestra). El golpe se calcula ahora antes que el núcleo 2 en cada bloque. `KickPeak` y `KickFrom` no van al Inspector (si suena fuerte, se baja kv); `KickEnd`, `KickEcho` y `KickDuck`, sí.
- **Se aparta de la spec**: el eco no se vacía al empezar otro golpe. En la maqueta cada golpe tiene su eco y la cola del anterior sigue apagándose; con una sola línea lineal sale lo mismo. Se vacía solo al recolocar. Con `KickEcho` 0 el eco ni se calcula.
- Medido (Release, sin Godot): con pico ×3, 25 %, `KickEnd`, `KickEcho` y `KickDuck` a 0, la salida es igual muestra a muestra que la de la etapa 1 en las tres naves. Coste de tu nave: 0,39–0,53 ms de media por frame, peor 1,8 ms (VECTOR; 0,9 las otras), sin basura.
- **Trampas**: la cola del eco dura hasta 1,5 s tras el golpe; los tests que esperan silencio justo después de otro golpe ponen `KickEcho` a 0. Con todas las capas apagadas y velocidad, sigue sonando lo que no es capa (las voces de gas y freno): para comprobar el silencio del golpe, mirar `Active` y `EchoActive`.

## Sonido 4: etapa 3, firma de cada nave (cierre, 0.32.0)

(spec `docs/sonido-4-nucleo2-firma.md`, sección 4): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec; versión 0.32.0.

- `ShipSignature` (capa `Signature` = 8): V2, B2 y H1 con el tsik de BLADE y el quejido de HAMMER dentro. El tsik lo decide `GasBrakeEvents` (`HasTsikLift`, `HasTsikBrake`); con F7 no salta al soltar. La irregularidad de HAMMER usa la semilla común, igual en los dos canales (en la maqueta es una sola fuente); los ruidos de V2 y del tsik van por canal. Subgrupo «Firma» del Inspector.
- **Decisión del usuario**: firma al **75 %** (tsik y quejido bajan con ella). Con el núcleo al 30 %, la firma al 100 % de la maqueta sonaba casi tan fuerte como él.
- Medido: firma sola, a 277 km/h, a menos de 0,5 dB de la maqueta en las tres naves (canal izquierdo, antes del compresor); unos 10 dB por debajo del núcleo al 100 % (14 BLADE, 9 HAMMER), no los 8 de la spec. Con la capa apagada, salida igual muestra a muestra que la etapa 2. Coste: unos 0,05 ms más por frame; todo junto, 0,4–0,6 ms de media y peor 1,2 ms, sin basura. Tsik y quejido, sin medir contra la maqueta.
- **Trampas**: las pruebas de «sin basura» fallaban a ratos (cada vez una) por el JIT escalonado de .NET, que reserva en el hilo que llama al recompilar los métodos calientes; con `DOTNET_TieredCompilation=0` nunca. Ahora calientan antes con `JitWarmup`. La irregularidad de HAMMER hace fluctuar su nivel ±0,5 dB: medir 9 s o más.

## Sonido 5: etapas 0 y 1, inventario y núcleo 2 de los rivales

(spec `docs/sonido-5-rivales-completos.md`, secciones 1–3, maqueta `designs/sonido-rivales.html`, rama `feature/audio-rivals-full`, sin subir versión hasta la etapa 3): hechas, con tests de la lógica pura y validadas por el usuario jugando. Tu nave no cambia.

- Inventario: el freno no llegaba al sonido del rival (ahora sí, de `LastInput`) y no tenía el bajón al soltar (añadido, con los ajustes de «Gas y freno» de tu nave). Cada piloto ya sale con su reacción (0,15–0,40 s y las malas salidas): no hace falta `StartReaction` ni tocar la IA. Empuje del rival en **0,075·g** (decisión de la sonido-3), no el 0,15 de la spec y la maqueta.
- **La IA pisa a pulsos**: medido en `circuit_01`, unas 12 sueltas por segundo y frenadas de unos 3 frames; sueltas de más de 1,5 s solo en BLADE (0–3 en 3 vueltas). Con eso el tsik saltaría sin parar y el núcleo 2 temblaría. **Decisión del usuario**: gas y freno retenidos solo para el sonido (`RivalDriveHold`): suelto tras **0,25 s** sin pisar; frenando hasta **0,3 s** tras el último pulso. Con 0 s, las entradas tal cual.
- Núcleo 2 del rival (`AntiGravCore`, uno por rival): tono con desafinado y Doppler, sin cabina, × 0,87 y su capa; fuera del volumen de ralentí (parado ya calla). A más de 400 m la conducción y el núcleo 2 siguen avanzando sin calcular voces. Subgrupo **Rivales** del Inspector: capas (núcleo, empuje, núcleo 2, soplido), Doppler y retenidos; una capa a 0 no se calcula.
- Medido (Release, sin Godot): con las capas nuevas a 0 y sin retenidos ni bajón, salida igual muestra a muestra que antes en las tres naves. Coste de 7 rivales: **0,26 → 0,51 ms** de media por frame, p99,9 ≈ 0,9 ms, peor 1,3 ms, sin basura. En Godot, sin medir.

## Sonido 5: etapa 2, golpe al retomar el gas de los rivales

(spec `docs/sonido-5-rivales-completos.md`, secciones 4 y 7): hecha, con tests de la lógica pura y validada por el usuario jugando.

- Cada rival con su `GasKick`, su `KickVoice` y su `PujjVoices` (el pop), con los ajustes de tu nave; avanzan por bloque dentro del sintetizador, con el gas retenido. Golpe, eco y pop × 0,87 y la capa `rkick`, fuera del volumen de ralentí; el tono del golpe × desafinado y Doppler de cada bloque (`KickVoice.Block` con multiplicador; tu nave, 1). Sin bolas de fuego.
- Salida en parrilla: sin cambios de IA (cada piloto ya pisa con su reacción). Por el retenido, soltar antes del pico corta el golpe 0,25 s después de soltar, no al momento.
- Medido (Release, sin Godot): con la capa a 0, salida igual muestra a muestra que la etapa 1 en las tres naves. Coste de 7 rivales: **0,52 → 0,62 ms** de media por frame, también con los 7 golpes a la vez; p99,9 1–1,5 ms, sin basura. Pico de un rival a 4 m: 0,97 → 1,00 (lo recoge su `tanh`).
- **Trampas**: un rival que nace con el gas pisado da golpe en el primer bloque (pisa con g = 0); en el juego no pasa (en parrilla no pisa hasta el GO y la recolocación lo impide). En las pruebas, crear el rival sin gas y pisar después.

## Sonido 5: etapa 3, firma de los rivales (cierre, 0.33.0)

(spec `docs/sonido-5-rivales-completos.md`, sección 5): hecha, con tests de la lógica pura y validada por el usuario jugando.

- Cada rival con su `ShipSignature` (V2, B2, H1), × 0,87 y la capa `rsig`, con su nota × desafinado y Doppler. Va al 100 % de su capa, no hereda el 75 % de la firma de tu nave (como la maqueta). Tsik de BLADE y quejido de HAMMER con la capa `revt`, aparte de la firma: `ShipSignature.Block` gana un volumen del quejido y un factor de su tono (tu nave pasa los de antes). El tsik usa el gas y el freno retenidos, y la fuerza de frenada `brS` del rival se calcula en su sintetizador.
- Medido (Release, sin Godot): con `rsig` y `revt` a 0, salida igual muestra a muestra que la etapa 2; tu nave, igual. Coste de 7 rivales: **0,59 → 0,79 ms** de media por frame; picos iguales que antes. Con toda la spec, de 0,26 a 0,79 ms.
- **Trampas**: el quejido tarda en apagarse unos 0,3 s más por el freno retenido; las pruebas que esperan el silencio tras frenar necesitan 3 s.

## Sonido 6: etapas 0 y 1, inventario y cola del boost de tu nave

(spec `docs/sonido-6-cola-boost.md`, secciones 1–4, 6 y 7, maqueta `designs/sonido-cola-boost.html`, rama `feature/audio-boost-tail`, sin subir versión hasta la etapa 2): hechas, con tests de la lógica pura y validadas por el usuario jugando. Solo tu nave.

- Inventario: `ShipBoost` no distinguía cómo acababa el impulso. Ahora cuenta los finales (`ImpulseEnds`) y apunta el último (`LastImpulseEnd`: `Completed`, `Braked` o `Stopped`), sin cambiar el boost; `Reset` y cancelar sin impulso no cuentan. Los rivales usan el mismo `ShipPhysics`: también tienen el dato de la cancelación por frenada.
- **Decisión del usuario**: si el impulso lo corta la meta (`canDrive` falso), cola **entera**, como si acabara solo (habrá una secuencia de cámaras al acabar). Solo frenar da la corta.
- **Se aparta de la spec** (manda la maqueta): la nota parte del objetivo de tono del núcleo (`rateNow`, como el golpe), no de `Rate` suavizado; la saturación limita la entrada a −1…1 (WaveShaper); cada chasquido del chisporroteo con amplitud al azar hasta ±1 (20 %) o ±0,4, no fija. El búfer del chisporroteo guarda solo los chasquidos (posición y valor), igual en los dos canales.
- Recolocar no toca el boost: si recolocas en pleno impulso, la cola suena cuando acabe. Lo que se corta en silencio es la cola que ya suene (y con F10).
- Medido (Release, sin Godot): sin cola, salida igual muestra a muestra que el commit anterior en las tres naves y los dos canales. Pico de la cola entera sobre el rugido del boost: VECTOR +4,1 dB, BLADE +4,2, HAMMER +4,7 (la spec, unos 3 y 4). Coste: +0,02–0,05 ms de media por frame, sin basura.
- **Trampas**: la cola de V3 (τ D/2,6) solo está a unos −53 dB de su pico al quitarse a los 2,4·D; la prueba de −60 dB de la spec se cumple en valor absoluto (dBFS), no respecto al pico.

## Sonido 6: etapa 2, cola del boost de los rivales (cierre, 0.34.0)

(spec `docs/sonido-6-cola-boost.md`, sección 5): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec; versión 0.34.0.

- Cada rival con su `BoostTail`, disparada desde `RivalShip` con el mismo contador de finales que tu nave: entera o corta según cómo acabe su impulso (los rivales sí tienen la cancelación por frenada; en la maqueta, siempre entera). × `RivalTail` (0,87, en el subgrupo Rivales; a 0 no se calcula), fuera del ralentí; pasa por la distancia y la cabina. El disparo se apunta y la cola empieza en el bloque siguiente, con el objetivo de tono × desafinado y el Doppler de ese bloque, fijos durante la cola. A más de 400 m ni empieza ni queda pendiente, y la que suena se corta al alejarse.
- Medido (Release, sin Godot): sin cola, salida igual muestra a muestra que la etapa 1, rivales y tu nave. Coste de 7 rivales con las 7 colas a la vez: **0,65 → 0,76 ms** de media por frame, sin basura.

## Rivales: saltos en las crestas

(sin spec, a petición del usuario; rama `feature/rival-crests`): hecha, con tests de la lógica pura y validada por el usuario jugando.

- Los rivales casi no saltaban porque el perfil de velocidad bajaba la punta en las subidas (× 0,76 a 8°) y la frenada lo convertía en frenar antes de cada subida. Ahora la subida no baja el límite (la física ya quita el exceso, como al jugador); la bajada sí lo sube. Cambia también el piloto de F7.
- **Decisión del usuario**: protección para no irse al muro (`CrestGuard`). En cada cresta donde despegaría, simula el vuelo (gravedad, velocidad en planta fija); si en el aire el perfil pide frenar (más de 1 m/s) o la trazada gira más de lo que da `AirTurn`, baja la velocidad de la cresta lo justo (bisección, nunca por debajo de la de despegue) y recalcula la frenada.
- Medido (simulación, 20 pilotos × 3 naves, solos, 3 vueltas en TEST HILLS): antes, saltitos de 0,2–0,6 s con caída de 0,1 m/s; ahora despegan hacia el metro 930 a 357–392 km/h, 2,3–2,9 s en el aire, aterrizan a 8–25 m/s más de 130 m antes de la curva; 0 roces y 0 recolocaciones; carrera 1,6–1,8 s más rápida (−2,5 a −2,9 %). En TEST HILLS la protección no llega a actuar; con la cresta 300 m más adelante (aterrizaje en la curva), sin ella el rival toca el muro y con ella no. Pista llana: perfil idéntico (equilibrio de `circuit_01` intacto).
- Sin medir: carrera con tráfico (contactos en el aire, rebufo).

## Sonido 7: etapa 1, aterrizaje de tu nave (spec 2.0)

(spec `docs/sonido-7-aterrizaje.md` v2.0, la reescrita por el usuario tras probar la 1.0, que «sonaba a tirón de goma»): hecha, con tests de la lógica pura y validada por el usuario jugando. Sustituye a la voz de la 1.0 (masa, crash, chatarra, roce y chispas), que se quita; se quedan el disparo, los niveles con el mínimo de 1 m/s, los cortes y el filtro de cabina.

- **Decisión del usuario** (en la 1.0): todo lo de fuera de la nave oído desde cabina pasa por `CabinFilter`. Por ahora solo el aterrizaje; los golpes que ya había, en la etapa 1b.
- `LandingGenerator` es el `genLanding` de la maqueta casi línea a línea, con `SynthRandom` (`Reseed`, para no crear otro) y `Math.round` como `floor(x + 0,5)`.
- **Dónde se calcula** (punto dudoso de la spec): el fuerte tarda unos 7 ms (Release), demasiado para el frame del aterrizaje. Lo calcula `LandingRenderer` en un hilo propio de cada nave, creado una vez. `EngineSynthView.Fill` lo recoge cuando está, en menos de 30 ms; si llegan dos antes de recogerlo, vale el último. Al arrancar calcula uno en vacío para que el JIT no retrase el primero.
- Tres búferes de 2 s reservados por nave (el que suena, el que se funde y el que se calcula). El mismo búfer en los dos canales: la maqueta es mono.
- El roce base sc va hasta 0,9 s en el Inspector (antes 2), para que quepa en el búfer. Sin los ajustes de chispas de la 1.0.
- **Se aparta de la prueba 13**: en cabina, el realce de graves (+5 dB, el de la maqueta) sube el golpe de chasis hasta 1,2. La spec da por hecho un `tanh` a la salida que tu nave no tiene desde la sonido-4: lo recoge el limitador de Master. Fuera de cabina el fuerte llega como mucho a 0,95.
- Medido: sin aterrizajes, salida igual al bit que el commit anterior (las tres naves, en cabina y fuera); aterrizar no reserva memoria; la mezcla solo lee el búfer.

## Sonido 7: etapa 1b, lo de fuera de la nave por el filtro de cabina

(decisión del usuario en la spec 7: todo lo de fuera de la nave, oído desde cabina, con filtro): hecha, con tests de la lógica pura y validada por el usuario jugando. Solo tu nave: los rivales ya tenían su filtro de cabina.

- En cabina pasan por `CabinFilter`, junto con el aterrizaje, el petardeo, el soplido al soltar, la válvula, el golpe al retomar con su eco y su pop, la firma con tsik y quejido, la cola del boost, el aerofreno y el freno magnético. El núcleo, las capas y el núcleo 2 no, porque ya cambian con la cabina por su cuenta.
- Con el filtro sin trabajar (fuera de cabina, ya asentado), la suma va en el orden de antes: salida igual al bit que el commit anterior (las tres naves, con todos los golpes). En cabina, unos 5 dB menos de agudos en esos golpes.
- `CabinFilter.Idle` desaparece: con la firma y el magnético el filtro trabaja casi siempre en cabina.
- Medido (Release): +0,01 ms por frame en cabina, sin basura.

## Sonido 7: etapa 2, aterrizaje de los rivales (cierre, 0.34.1)

(spec `docs/sonido-7-aterrizaje.md` v2.0, sección 5): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec; versión 0.34.1. Regla nueva en CLAUDE.md: lo de fuera de la nave, oído desde cabina, con filtro.

- Cada rival con su `LandingVoice`, disparada desde `RivalShip` con los umbrales y el mínimo de tu nave y su propia semilla. Sin Doppler. A más de 400 m no se pide, y si se aleja mientras suena, se corta. Al recolocar se calla y lo pedido ya no se entrega.
- Todos los rivales comparten un hilo (`Player.RivalLandings`, `LandingRenderer` con una plaza y tres búferes por rival, unos 1,15 MB cada uno). Dos aterrizajes a la vez se calculan uno detrás de otro (el segundo, ~15 ms en Release).
- **Decisión del usuario** (con el 0,87 de la spec «se oyen muy flojo», y tampoco bastó subirlo ×5): el aterrizaje va **fuera del tanh** del rival, que se comía la ganancia (×5 daba unos +4 dB). Pasa por su propia copia del filtro de distancia y de la cabina y se suma a la salida, con factor 1 (`SynthRivalLanding`). Además se oye de lejos: × (d / `RivalReach`)^0,7 (`SynthRivalLandingFar`; 0 atenúa como el motor). Tras el reproductor 3D, en pico: 0,9 a 5 m, ~0,45 a 50 m, ~0,3 a 150 m (antes ~0,1 y ~0,03).
- TEST HILLS pasa a RACE sin final (`EndlessRace`), como el óvalo, para ver saltar a los rivales sin que acabe la carrera.
- Trampa: los rivales no limpian su filtro de distancia al callar a más de 400 m; si vuelven a acercarse con algo sonando, se oye un resto unos milisegundos (ya pasaba con la cola del boost; no tocado).
- Las pruebas de tiempos del aterrizaje (25 y 30 ms, en Release según la spec) fallaban a veces con Godot abierto o el editor lanzando pruebas. Van aparte (`LandingTimingTests`, sin correr a la vez que las demás), valen el mejor de 8 intentos y en Debug admiten el doble.
- Medido: sin aterrizajes, salida de los rivales igual al bit que el commit anterior (las tres naves, en cabina y fuera, con distancia y Doppler cambiando).

## Sonido 8: etapas 0, 1 y 1.1, inventario, golpes de choque en tu nave y siseo entre naves

(spec `docs/sonido-8-choques.md` v1.1, rama `feature/audio-collisions`): hecha, con tests de la lógica pura y validada por el usuario jugando. Los golpes medios y fuertes contra la barrera (B · pesado) y entre naves (A · dos cascos) suenan en tu nave; el roce, en la etapa 2, y los rivales, en la 3.

- **Decisiones del usuario** (revisión con la maqueta, spec 1.1): límites de las pruebas 4, 8 y 10 ajustados a lo que da la maqueta (la barrera fuerte llega a 0,975; el roce de barrera, a 0,67; las chispas del roce ya saltan ~0,7 entre muestras); un golpe entre naves con tu nave en la pareja suena en la tuya, embista quien embista; la mezcla, la del aterrizaje como quedó (sin tanh en tu nave; en los rivales, fuera de su tanh, factor 1 y ley de lejos). Tras probarla: las chispas de soldadura del golpe entre naves sonaban a «caja de caramelos» y pasan a un siseo sin chasquidos (3.5); la barrera no cambia.
- Inventario: los avisos se escuchan en un solo sitio, `Main.UpdateCollisionEffects`, a 60 Hz. Medido con el piloto en RACE (75 s): el roce entre naves parpadea hasta 18 cortes por segundo en una pareja (huecos de ~33 ms) y el de barrera hasta 5; golpes, como mucho uno por segundo y nave. El aplastado contra la barrera y el roce por detrás no salieron con el piloto.
- Las capas no se comparten con `LandingGenerator`: allí van con valores fijos y otras subidas, y el aterrizaje no podía cambiar. Se comparten `Biquad`, `SynthRandom` y `LandingVoice` (sirve tal cual de voz de golpe, con su fundido de 5 ms).
- `CollisionRenderer` va en un hilo propio (con el del aterrizaje, los dos juntos pasarían de 30 ms); tu nave, dos plazas (barrera y naves) con tres búferes de 4 s cada una.
- `CollisionSoundGate` decide por las 8 naves (ventana de 0,6 s por nave y tipo, fuerte tras medio, una vez por pareja, tope de 4 con sustitución del rival más lejano, recolocación); de momento solo actúa lo que cae en tu nave.
- Comprobación de la traducción: la maqueta con el aleatorio de `SynthRandom` y la misma semilla da los mismos valores muestra a muestra (prueba fija con los cuatro golpes). En JS un golpe tarda ~43 ms; en C#, menos de 25 ms (prueba de tiempos).
- Medido: sin golpes, salida de tu nave igual al bit que el commit anterior (las tres naves, en cabina y fuera, con aterrizaje); tocar golpes no reserva memoria. Carrera de 90 s sin ventana con el piloto: un golpe entre naves sonó en tu nave, sin errores.
- Trampa: corriendo sin ventana con `--fixed-fps` el motor avisa de cortes del búfer (`Engine buffer underrun`) sin parar: el audio falso va a tiempo real y la simulación no; no es un fallo.

## Sonido 8: etapa 2, roce continuo en tu nave

(spec `docs/sonido-8-choques.md` v1.1, sección 4 y regla 4 de la 5): hecha, con tests de la lógica pura y validada por el usuario jugando. Suena el roce contra la barrera, de lado y por detrás en tu nave; los rivales, en la etapa 3.

- `ScrapeVoice` es el `process` de la maqueta traducido casi línea a línea (bloques de 128, grano de clic al arrancar, suelta de 0,119 s). Comprobado con el aleatorio de `SynthRandom`: los tres tipos dan los mismos valores muestra a muestra que la maqueta.
- Qué roce es: barrera si hay contacto con ella sin golpe nuevo; si no, un aviso de tu nave sin golpe nuevo con roce de lado o por detrás. Lo decide `CollisionSoundGate.Scrape` por nave (ya preparado para las 8).
- Decisiones (spec 1.1 y propias): el roce se apaga a los 0,15 s del último aviso (`SynthScrapeHold`), así el parpadeo medido en la etapa 0 (huecos de ~33 ms) no lo hace tartamudear; cambiar de tipo sonando no rearranca ni hace clic, solo cambia los parámetros, y su G se suaviza en ~10 ms. Suena en la mezcla de fuera como los golpes (filtro de cabina, sin tanh). Recolocar, reiniciar y F10 lo callan al momento.
- Medido: sin roces, salida de tu nave igual al bit que el commit anterior; `Mix` no reserva memoria. Carrera de 90 s sin ventana con el piloto: un roce por detrás detectado, sin errores.
- Trampa: sin ventana, el roce sigue «activo» muchos segundos de juego tras parar; es el audio falso a tiempo real frente a la simulación acelerada (en tiempo real tarda lo que debe), no una voz colgada.

## Sonido 8: etapa 3, golpes y roce de los rivales (cierre, 0.35.0)

(spec `docs/sonido-8-choques.md` v1.1, sección 6): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec; versión 0.35.0.

- Cada rival con dos voces de golpe (`LandingVoice`, barrera y naves) y su `ScrapeVoice`. Los golpes se calculan en un hilo para todos (`Player.RivalHits`, `CollisionRenderer` con dos plazas por rival: unos 32 MB reservados al montar la carrera).
- **Decisión del usuario** (etapa 1, en vez del 0,87 de la spec): van por el camino del aterrizaje del rival, fuera de su tanh, por su copia del filtro de distancia y de la cabina, con la ley de lejos del aterrizaje (`SynthRivalLandingFar`) y factor 1 (`SynthRivalCollision`, nuevo). Sin Doppler.
- `Main` reparte lo que decide `CollisionSoundGate` a tu nave o al rival por su id. El roce entre dos naves suena una vez, como los golpes: en tu nave si está en la pareja; si no, en la de menor id. Lo de un rival a más de 400 m de tu nave ni llega a la puerta (no ocupa voces del tope).
- Al cruzar los 400 m el roce se suelta y se apaga sin clic (el rival sigue calculando solo eso); los golpes se cortan, como su aterrizaje.
- Medido: sin choques, salida de tu nave y de los rivales igual al bit que el commit anterior (con aterrizaje, en cabina y fuera, cruzando los 400 m); mezclar golpes y roce no reserva memoria. Carrera de 90 s sin ventana con el piloto: golpes de barrera y entre rivales, roces de barrera y de lado, sin errores.
- Trampa: un hilo para todos los rivales; varios golpes a la vez (la salida) se calculan uno detrás de otro y el último puede llegar unas decenas de ms tarde.

## Sonido 8: etapa 1.2, fuerte entre naves F3 y F2

(spec `docs/sonido-8-choques.md` v1.2, sección 3.6): hecha, con tests de la lógica pura y validada por el usuario jugando. La 1.2 venía solo en la maqueta; la sección 3.6 de la spec se escribió a partir de ella (con permiso del usuario).

- El fuerte entre naves deja A · dos cascos: F3 · chapa hundida con la vista fuera y F2 · choque de coches en cabina. La vista es la de tu cámara al pedir el golpe, también en los rivales (`CollisionRenderer.Request(…, cockpit)`); si cambia mientras suena, sigue como empezó. Duran 3,70 s (caben en el búfer de 4 s).
- Comprobado muestra a muestra contra la maqueta (semilla 12345); el medio entre naves y la barrera, sin cambios. Pico en 20 semillas: F3 0,977 y F2 0,955 (límites 0,98 y 0,96, los de la maqueta).
- Medido: calcularlo tarda en Release 20,5 ms (F2) y 18,2 ms (F3), por 11,6 ms la barrera; en Debug (el editor), unos 60 ms. La prueba de tiempos admite el triple en Debug. Probado por el usuario en el juego sin pegas.

## Sonido 7 v3.0: el aterrizaje, con el golpe medio entre naves

(spec `docs/sonido-7-aterrizaje.md` v3.0): hecha, con tests de la lógica pura y validada por el usuario jugando. Sin subir versión (entra en la 0.35.0, sin mezclar aún).

- El aterrizaje deja su generador de siete capas: `CollisionGenerator.RenderLanding` da el golpe medio entre naves (A · dos cascos con siseo, la forma del medio en los tres niveles) con G y k de su nivel; el suave, con la variante sin roce corto, granos ni siseo (`HIT.ship[9]` de la maqueta; con duración 0 no gastan aleatorios). Dura 2,97 s.
- Se quitan `LandingGenerator`, `LandingScrape` y los parámetros `SynthLandingMediumScrape` y `SynthLandingStrongScrape`. `LandingRenderer` usa el generador de choques, con búferes de 3 s (los rivales, ~1,7 MB cada uno en vez de ~1,15).
- Los rivales siguen con su mezcla del aterrizaje (fuera de su tanh, factor 1 y ley de lejos; decisión de la sonido-7 v2.0), no con el × 0,87 de la spec.
- Comprobado muestra a muestra contra `genLandingV3` (semilla 12345); con G 0,5 y k 0,6, igual al golpe medio entre naves; los choques, sin cambios. Pico en 20 semillas: 0,416 / 0,637 / 0,803 (límites 0,45 / 0,66 / 0,82).

## Sonido 9: etapa 1, circuito Circuit_Tunnel-Test

(spec `docs/sonido-9-tuneles.md` v1.1, sección 2, rama `feature/audio-tunnels`): hecho, con tests y validado por el usuario jugando.

- `circuit_tunnel_test.tres`: los mismos puntos de `test_hills`, plano, sin avisos de curva ni cresta; vuelta de 2.142,4 m; túnel de 821 a 1221 m en la recta 2, sin avisos de validación. En el catálogo, detrás de `test_hills`.
- Checkpoints repartidos solos a ¼, ½ y ¾, como en `test_oval` (decisión del usuario), no a la salida de las curvas como dice la spec: ≈ 535, 1071 —dentro del túnel— y 1606 m.
- `EndlessRace = true`, como los otros circuitos de pruebas: RACE con vueltas libres.
- Las firmas de `test_oval` y `test_hills` quedan fijadas en un test, junto a la de `circuit_01`.

## Túnel de paneles: etapa 1, Blender

(spec `docs/circuito-tunel.md` v1.0, sección 3): hecha y validada por el usuario con las capturas y el `.blend`.

- `art/blender/tunnel_panels.py` pasa `buildModule(2)` y `buildMouth` de la maqueta; deja `assets/tunnels/tunnel_panels.glb` (módulo 856 triángulos, cada boca 480) y su manifiesto. Determinista: mismo `.glb` (sha256) en ejecuciones seguidas.
- Decisiones del usuario en el inventario: todo en `feature/audio-tunnels` (no en `feature/tunnel-panels`), Circuit_Tunnel-Test ya hecho en la sonido-9, la celosía de `elementos-circuito` (que sí estaba hecha) se quita entera en la etapa 2, el tubo se estira de ancho a la pista de 40 m (×1,57, 44 × 11 m) y sin niebla (la carrera no tiene).
- Las capturas montan, solo para ellas, una boca, 10 módulos y la otra boca seguidos, con colores provisionales; no se exportan.
- Trampas: el exportador de glTF da la vuelta a la v, así que en Blender se guarda 1 − y / 11; el script relee el `.glb` y comprueba UV, piezas, materiales y dos caras. Godot importa la raíz con su giro: hay que aplicar la transformación del nodo para tener las (x, y, z) de la maqueta.

## Túnel de paneles: etapa 2, Godot (cierre, 0.36.0)

(spec `docs/circuito-tunel.md` v1.0, secciones 2, 4 a 7): hecha, con tests y validada por el usuario jugando.

- `TunnelBuilder` lee las piezas del `.glb` con la transformación de sus nodos, `TunnelBender` las dobla por el marco de la pista y sale una `ArrayMesh` por túnel y material, con `tunnel_panels.gdshader` (sin luces, `cull_disabled`). El latido es `TunnelBeat`; su tiempo lo pasa `TrackElements._Process`, así que se congela en pausa. La celosía octogonal y `TunnelPulse` desaparecen.
- Decisiones del usuario al validar, fuera de la maqueta:
  - **Relieve**: las juntas son un resalte de 8 cm con los cantos en bisel y la franja va hundida entre dos rebordes de 16 cm, que son tubo y recogen su brillo. El módulo pasa de 856 a 1288 triángulos. En el shader, las caras que la cámara ve de lado bajan hasta el 50 %, para que se lea el relieve; ni la piel exterior ni el borde de las bocas.
  - **Tubo y marco más oscuros** que en la maqueta (`Palette.TunnelShell` y `TunnelFrame`, más o menos a la mitad): en la carrera se veían grises y claros.
  - **Circuit_Tunnel-Test con 2 checkpoints** (714 y 1428 m), los dos fuera del túnel. Un checkpoint dentro del túnel asomaba por las paredes y el techo, y para un circuito de pruebas no vale la pena hacerle un arco.
- El borde de las bocas va a 1 ± 0,13, no a 1,5 ± 0,2: la carrera no tiene tonemap y a 1,5 el naranja se recortaba en amarillo. Es el naranja de la maqueta (`Palette.TunnelEdge`), no `Palette.Orange`.
- Medido con cámara libre por el túnel, sin vsync: peor frame de 3,7 a 10,4 ms según la vista.
- Trampas: la x de las piezas se estira con `(medio ancho + 2) / 14` y las normales con la inversa de esa escala. Si cambia el `.glb`, Godot hay que reimportarlo (`--import`) antes de una sonda con `-s`. Mirando al fondo del túnel, las juntas lejanas hacen algo de moaré.

## Sonido 9 v1.2: etapa 1, tu nave

(spec `docs/sonido-9-tuneles.md` v1.2, secciones 3 a 6 para tu nave): hecha, con tests y validada por el usuario jugando.

- `TunnelHearing` dice cuánto está dentro tu nave (u, rampas de la spec) y cuándo cruza una boca (solo hacia delante, nunca en el primer paso ni en un salto de más de 50 m, ni tras reaparecer). `Main` lo crea solo si el circuito tiene túneles; si no, no se crea nada y el sonido sale idéntico, bit a bit.
- `TunnelFx` es la B Catedral de la maqueta (peines de pared, eco del techo, cola Freeverb); `LowShelf` sube los graves con u. El golpe de boca (`MouthGenerator`) se calcula en su hilo (`MouthRenderer`, como el aterrizaje) y suena como sonido de fuera, con su filtro de cabina.
- Decisiones del usuario:
  - **Techo a 11 m** (el alto real del túnel de paneles), no 16 como la maqueta.
  - Tras probarlo, **graves +12 dB** (no +7) y **eco 2×** (no 1×): no se notaba la diferencia. Rangos del Inspector ampliados (graves 0–20 dB, eco 0–5).
- Fuera de la maqueta: el envío al efecto es la media de los dos canales y el eco vuelve un trozo después (~5 ms). En cabina el envío va al 55 % (sigue a la cabina) y la vuelta pasa por su propio `CabinFilter`.
- Medido con una sonda por el túnel a fondo, sin vsync: peor frame dentro de 4,5 a 8,4 ms, sin frames lentos. El pico de 15–30 ms que sale después, en la curva 2, sale igual sin túnel: es la nave de la sonda, que no gira y se estrella.
- Trampa: un `GD.Print` en `_PhysicsProcess` al cruzar una boca daba picos; la sonda no imprime nada mientras mide.

## Sonido 9 v1.2: etapa 2, rivales (cierre, 0.37.0)

(spec `docs/sonido-9-tuneles.md` v1.2, secciones 4.1, 4.3 y 5 para los rivales): hecha, con tests y validada por el usuario jugando.

- Cada rival tiene sus graves (uno en el motor, antes del filtro de distancia, y otro en lo de fuera del tanh) y su golpe de boca por el camino del aterrizaje (`MouthRenderer` de los rivales, una plaza cada uno). Su envío al eco lleva motor, soplido, aterrizajes, golpes, roces y golpe de boca. `Main` sigue con `TunnelHearing` a todas las naves: la tuya en la plaza 0, cada rival en 1 + su índice, con sus recolocaciones.
- Alineado (4.3): los rivales se llenan antes que tu nave (`EngineSynthView.ProcessPriority = 1` con túneles). Cada rival suma su envío en `TunnelSendBus`, contado en muestras de tu salida: su posición es la suya más el desfase entre lo que suena en los dos generadores (`ITunnelClock`). Tu nave lo lee 1024 muestras (≈ 21 ms) por detrás. El desfase solo se vuelve a medir si cambia más de 512 muestras.
- Fuera de la spec (decisiones técnicas, validadas jugando): el envío del rival va también × el volumen de los rivales (si no, con el volumen a 0 seguiría sonando su eco), y su golpe de boca lleva la ley de lejos del aterrizaje.
- Medido con tu nave parada antes del túnel y los rivales entrando, 45 s: 1 o 2 frames lentos por pasada, en los mismos momentos con túnel y sin él (19–45 ms en las dos; viene de la sonda, que recoloca tu nave cada frame con los rivales al lado).
- Trampa: el rival no puede alinearse antes de que tu nave suene. Si se alinea en el primer frame, mide un desfase falso de 1024 muestras que no se corrige y casi todo su envío llega tarde y se pierde. `ITunnelClock.Running` lo evita.

## Sonido 10: etapas 0 y 1, inventario y soplido de muros en tu nave

(spec `docs/sonido-10-muros.md` v1.0, rama `feature/audio-walls`): hecha, con tests de la lógica pura y validada por el usuario jugando. Los rivales, en la etapa 2.

- Inventario: barrera en los dos lados de todos los circuitos, sin huecos, a `BarrierOffset` (20,5 m con 40 de ancho), también dentro de los túneles (la pared del túnel queda a 22 m). Semiancho de colisión: VECTOR 2,63, BLADE 1,61 y HAMMER 2,5 m (la maqueta, 1,2).
- **Decisión del usuario**: el `gap` se mide desde la barrera real (20,5 m), no desde el medio ancho de la pista (20) como dice la spec: así `gap` 0 es el contacto.
- Fuera de la spec (decisiones técnicas):
  - El `gap` lo calcula `Main.UpdateWallSounds`, no la escucha de los túneles (`TunnelHearing` solo existe en circuitos con túneles).
  - Tu nave ya era estéreo (un `EngineSynth` por canal): la voz se calcula una vez en `EngineSynthView`, repartida en L y R, y cada canal la suma con lo de fuera (cabina, graves y envío). El envío al eco lleva la media de los dos canales, ya repartida, como la maqueta (allí el `StereoPanner` va antes del envío), no la señal mono de la spec.
  - La spec habla de `tanh(m · master)` en tu nave: no hay `tanh` desde la sonido-4; el soplido va antes de `× master`.
- Medido: con el soplido callado, la salida de tu nave es igual muestra a muestra; `Mix` no reserva memoria. Sonda con el piloto en `circuit_01` (~42 s): el soplido sonó en un tercio de los frames y llegó a tope; peor frame 27–37 ms y 1–2 frames lentos por pasada, igual que con sus volúmenes a 0.

## Sonido 10: etapa 2, soplido de muros de los rivales (cierre, 0.38.0)

(spec `docs/sonido-10-muros.md` v1.0, sección 6): hecha, con tests de la lógica pura y validada por el usuario jugando. Cierra la spec; versión 0.38.0.

- Cada rival lleva su `WallAirVoice` dentro de `RivalEngineSynth`, mono, sumada antes de sus graves, su filtro de distancia, su cabina y su tanh, y con su envío al eco. Su `gap` lo calcula `Main.UpdateWallSounds` con su semiancho; sin lado (lo pone su reproductor 3D). Capa `RivalWall` (`SynthRivalWall`, 100 %) en el subgrupo Rivales.
- A más de 400 m la voz vuelve a reposo; con la capa a 0 o lejos del muro, la salida del rival es igual muestra a muestra.
- Medido en RACE con el piloto en `circuit_01` (7 pasadas, ~40 s): el soplido de algún rival sonó en casi la mitad de los frames, hasta 6 a la vez; peor frame 12–31 ms y 0–2 frames lentos por pasada, igual con la capa y los volúmenes a 0.
- Visto una vez, con el soplido apagado: `InvalidOperationException: Handle is not initialized` en consola de una sonda. No se repitió en cinco pasadas más ni se sabe de dónde viene; no parece de esta spec.

## Kit de circuito base: etapas 0 y 1, inventario y Blender

(spec `docs/circuito-kit-base.md` v1.1): hechas, comprobadas con el script y con capturas.

- Revisión de la spec con el usuario (v1.1): catálogo copiado a `designs/catalogo-circuito.html`; anclaje Eje con semiancho de referencia `R` y margen en el manifiesto (el túnel es `R = 12`, margen 2); `Replaces` por lado (`barrier_lines_right` / `_left`); niebla volumétrica montada pero apagada hasta `escenografia`; aviso antes de dejar luz ambiente o tonemap en carrera; la ficha `.tres` pasa a la etapa 2; postes fuera de la barrera (22 m); tira adelantada 2 cm para no solaparse con las líneas viejas.
- Inventario: la carrera no tiene ni tonemap ni luz ambiente (`WorldStyle`, compartido con el menú); las dos barreras van en una sola malla (`BuildBarrierMesh`); `TrackFrame.At` interpola entre muestras cada ~4 m (~1,3 cm de cuerda en la curva de 150 m). Referencia sin vsync, TIME TRIAL con el piloto: `circuit_01` 1,63 ms de media en cabina y 2,32 en persecución; Circuit_Tunnel-Test dentro del túnel 1,44 / 1,86 y fuera 1,57 / 2,24; p99 por debajo de 2,9 ms, ningún frame de más de 16,7 ms y 1–3 picos de 9–15 ms por pasada.
- Blender: `kit_lib.py`, `kit_probe.py` y `run_kit.ps1` (ver `docs/arquitectura.md`). Sin ficha en esta etapa. Las capturas sustituyen a mirar el `.blend` (el usuario no lo abre): detalles del poste para biseles y normales, y una vista de las máscaras en emisión.
- Medido: juntas de módulo de la tira con error 1e-6 m; las marcas, 6e-4 en la normal. Dos ejecuciones, mismo `.glb` byte a byte.
- Trampas:
  - Los ejes del kit (x derecha, y arriba, z adelante) son **zurdos**. En Blender (diestro) las capturas salían reflejadas: la escena de captura va reflejada en x y las cámaras cuelgan de otra raíz. En Godot, `P + B·x + N·y` invierte la orientación: las normales llegan bien pero el orden de los triángulos queda al revés (el túnel no lo nota por `cull_disabled`). En la etapa 2, el lado derecho invierte el orden de los triángulos y el izquierdo, que ya va reflejado, no: al revés de lo que dice la spec en 2.2.
  - El bisel interpola las UV con varios hilos y su último bit cambiaba entre ejecuciones; también interpola el color por la malla, así que en los cantos un degradado de la máscara se corre hasta pendiente × ancho del bisel (la comprobación admite 0,05).
  - La raíz no puede llamarse `<Pieza>`: es el nombre de la pieza puntual y Blender renombraría el objeto.
  - `kit_probe` tiene una pieza continua y una puntual en el mismo `.glb`; la ficha tiene un solo `Kind`. Para la etapa 2: dos fichas (`kit_probe_strip`, `kit_probe_post`) sobre el mismo `.glb`, cada una con su objeto según el papel del manifiesto.

## Kit de circuito base: etapa 2, colocar y doblar

(spec `docs/circuito-kit-base.md` v1.1): hecha, validada por el usuario (pruebas manuales 3–6).

- Puro en `scripts/Circuit/Kit/` (reparto en módulos, anclaje y doblado, validación de colocaciones, `Replaces`, sorteo del suelo, trozos, manifiesto) y en Godot la ficha, la colocación, el registro y `TrackKitBuilder` (ver `docs/arquitectura.md`). `TunnelBender` dobla ya con `TrackBender` (mismas operaciones en float: la firma de Circuit_Tunnel-Test, fijada en su test, no cambia). Los túneles van también en trozos de 100 m. Material provisional `shaders/track_kit/kit_provisional.gdshader` (con luz, una cara, máscara B encendida) con colores de `Palette` (`KitProvisionalSurface`, `KitProvisionalLight`) hasta la etapa 3. El suelo se sortea al montar la carrera (`Track.FloorStyle`), aún sin uso.
- Se aparta de la spec:
  - La ficha no tiene `Anchor`: el anclaje sale del manifiesto y puede ir por superficie (`surfaceAnchors`; la luz de borde del suelo A va a Borde con el suelo a Eje). La ficha lleva `Object`, el objeto del `.glb` que usa.
  - `kit_probe` tiene dos fichas sobre el mismo `.glb`: `kit_probe_strip` (continua, `Replaces = barrier_lines_right`) y `kit_probe_post` (puntual). Circuit_Tunnel-Test lleva la tira en los dos lados y postes en `At` 0 y 1021, a 22 m.
  - Triángulos: se invierte el orden en el lado derecho, no en el izquierdo (ejes zurdos, ver la etapa 1). Las puntuales se reflejan una vez y se colocan con una rotación sin reflejo.
  - El túnel de 400 m sale en 5 trozos por material, no 4: no empieza en múltiplo de 100.
- Medido: `circuit_01`, TEST OVAL, TEST HILLS y Circuit_Tunnel-Test sin piezas, 7 capturas cada uno con cámara fija: idénticas byte a byte al commit anterior (también el túnel en trozos). Tiempos en Circuit_Tunnel-Test con el piloto, 40 s: con la pieza 1,50 ms de media, p99 2,40, peor 10,8; sin ella 1,52 / 2,38 / 10,8; ningún frame de más de 16,7 ms. La tira de calibración son ~96.000 triángulos por trozo (biseles) y no se nota.
- Trampas:
  - Godot no admite una superficie vacía: sin líneas de suelo no se crea `TrackMesh`, y con las dos barreras sustituidas su malla queda sin superficies (el material se crea igual para el destello).
  - El lector de `.tres` de los tests (`TrackFiles`) buscaba `Id = "` sin anclar y cogía el `PieceId` de la primera colocación: los campos se anclan a principio de línea.
  - Los colores de vértice del `.glb` llegan en crudo a Godot (0,5 → 0,498, solo el redondeo a 8 bits): sin conversión sRGB.
  - Si una ficha es válida pero su `.glb` o su manifiesto fallan al cargar, la pieza no se pone y lo que sustituía tampoco se dibuja (aviso en consola).

## Kit de circuito base: etapa 3, materiales y render (cierre, 0.39.0)

(spec `docs/circuito-kit-base.md` v1.1): hecha, validada por el usuario (pruebas manuales 7–11).

- Cinco shaders con luz en `shaders/track_kit/` sobre `kit_common.gdshaderinc` (ver `docs/arquitectura.md`), globales `vectory_time` / `vectory_wetness` / `vectory_ships` en `project.godot`, `TrackRenderProfile`, `TrackLightPool` (6 luces, cada 3 frames, fundido de 0,25 s) y `TrackKitUniforms`. Materiales de `kit_probe` en `assets/track_kit/kit_probe/materials/`: la marca de la tira con pulso que avanza, el aro del poste fijo. `kit_provisional.gdshader` queda para piezas sin material en su ficha.
- Se aparta de la spec (decisiones del usuario):
  - El perfil (SSR, SSAO, SSIL y sondas de reflejo cada 250 m) solo se aplica en circuitos con piezas del kit; el usuario lo deja así. Como son de pantalla, en esos circuitos también cambian el casco.
  - Luz ambiente: ya la había en carrera (la pone `ShipHull3D.SetUpWorldReflections`, no estaba en el inventario); no se añade tonemap.
  - Los colores de luz (`vec3`) van en bruto, como las líneas y el túnel. Los materiales toman sus colores de `Palette` con el metadato `palette` (parámetro → nombre, `Palette.TryGet`), pintados una vez por material.
  - Las piezas puntuales llevan el detalle sobre UV (`detail_on_uv`): su UV2 es constante.
- Medido: `circuit_01`, TEST OVAL y TEST HILLS, 5 capturas cada uno: idénticas byte a byte al commit anterior. En Circuit_Tunnel-Test con el perfil y sin él solo cambian las piezas; las líneas quedan iguales. Tiempos con el piloto, sin vsync, 1600×900: con perfil 1,90 ms de media, p99 2,75, peor 9,2–10,0; sin él 1,55 / 2,46 / 8,9–9,8; los frames lentos caen en los mismos sitios (s = 711 y la meta), ninguno de más de 16,7 ms.
- Trampas:
  - `SurfaceTool.GenerateTangents` + `CommitToArrays` pierde la UV2: se copian solo las tangentes a los arrays originales.
  - `RenderingServer.GlobalShaderParameterGet` y `GetList` solo funcionan en el editor (fallan en el juego).
  - El ruido sobre s de miles de metros perdía precisión en float: las celdas del hash se repiten cada 289.
  - Al comprobar capturas, la herramienta de lectura guarda las imágenes por ruta: cada pasada a una carpeta nueva.

## Suelo, pianos y barrera: etapas 0 y 1, inventario y Blender

(spec `docs/circuito-suelo-pianos-barrera.md` v1.1): hechas, validadas por el usuario con las capturas.

- Decisiones tras el inventario (spec v1.1): `escenografia` no existe, así que no hay superficie opaca, canto ni haces que sustituir y la losa va sin haces; las balizas de cresta bajan su base al labio (1,48 m); la regla de 1/600 da la curva 1 de Circuit_Tunnel-Test de ≈ 291 a 782 (no 300–771) y la prueba 1 usa lo medido; los huecos de menos de 10 m solo se juntan si giran al mismo lado (S de `circuit_01` en 2721–2727).
- Inventario: solo TEST HILLS tiene `CurveWarnings` (1371–1600) y `CrestWarnings` (996,3). Radio mínimo: `circuit_01` 28 m (s 2644), TEST OVAL 104, TEST HILLS y Tunnel-Test 125. El destello ya sale para todas las naves (8 por lado). Las chispas rebotan en la barrera a cualquier altura. Derrape y aterrizaje leen `TrackFrame.SurfaceUnder`; las chispas, `ICrashGround`; no hay sombra de contacto y el brillo de levitación es del casco. La luz en pista de las naves va a la capa 2 (`ShipWorldLights.TrackLightLayer`) y el kit está en la 1. `Main` pasa los destellos con LINQ cada frame (se arregla en la etapa 4).
- Se aparta de la spec o de la maqueta: la franja azul va enrasada en el bisel (en la maqueta queda 1,5 cm dentro del panel y no se vería); chevrons de 0,26 m de grueso, como la maqueta (la spec decía 0,13), en placa de dos caras para las dos barreras; juntas del Wipeout HD de 6,4 mm (el 0,8 de la maqueta; la spec no lo daba); sin anclajes a 19,86 m (bajo la luz del borde); las tiras de luz del suelo bajan hasta 9 mm por debajo para no dejar rendija sobre el bisel de las juntas. Suelos y losa son medio perfil colocado en los dos lados. El piano tiene el naranja de 0 a 2,5 y el grafito de 2,5 a 5; la tapa de entrada es grafito y la de salida naranja.
- Medido: juntas de módulo con error de 1e-6 m (1e-4 en la barrera y 8e-4 en las juntas de luz del piano). Triángulos por módulo: losa 180, suelo A 1.020, Wipeout HD 4.688, piano 492 (tapas 146), barrera 1.100, chevron 48. Cuatro ejecuciones de cada pieza, mismo `.glb`; `kit_probe` igual byte a byte.
- Trampas:
  - El bisel cambiaba el último bit de algunas UV entre ejecuciones y el redondeo a 1e-6 no basta cuando el valor cae en el borde: se recalculan desde la posición (`uv_from_position`).
  - La comprobación de junta de módulo exige filas en z = 0 y z = M por material: falla con el trazo de los pilotos (`seam_free`) y con las placas del piano, cada una en un extremo (`seam_groups`, se comprueban juntas).
  - En las capturas, la mitad de la pista se ve oscura por la luz, no por las normales.

## Suelo, pianos y barrera: etapa 2, montaje

(spec `docs/circuito-suelo-pianos-barrera.md` v1.1): hecha, validada por el usuario jugando (manual 4–8).

- Los cuatro circuitos llevan en `Pieces` `track_slab`, `floor_wet`, `floor_wipeout`, `kerb_ramp` (sin `Spans`) y `barrier_panels`; `kit_probe` sale de Circuit_Tunnel-Test (sus archivos se quedan). `Track.ValidateKit` deja solo el suelo sorteado (`TrackPieceDef.Floor`), cambia los pianos sin `Spans` por una colocación por lado con los de `KerbPlanner` (`TrackPieceDef.Planner`) y añade la pieza puntual `barrier_chevron` en cada sitio de `CurveChevronLayout` (`TrackPieceDef.CurveChevrons`, a medio ancho + 0,49 m). Va después de `ValidateElements`.
- Chevrons y cresta: la barrera sustituye también `curve_chevrons_left` / `_right` (claves nuevas de `KitVisuals`, por lado); `TrackElements` no dibuja los chevrons de líneas de esa barrera. El tramo de cresta va en la máscara A del material `M_BarrierPanelsStripe` (`CrestStripe.Weight`, 0,5 en el borde del tramo, fundido de 3 m) y el provisional lo pinta con `Palette.CrestBarrier`; sin latido hasta la etapa 3. Las balizas salen de `Track.BarrierTop` (1,48 con la barrera del kit). `L_BarrierGlow` respeta `every` (uno de cada 3 módulos).
- Pianos calculados (m de s):
  - Circuit_Tunnel-Test y TEST HILLS: derecha 428,5–644,5 y 1.499,5–1.715,5; izquierda 683,8–842 y 1.754,8–1.913 (el de 842 entra ≈ 21 m en la boca del túnel; se deja así).
  - TEST OVAL: derecha 312–486 y 1.109–1.283; izquierda 517–656 y 1.314–1.453.
  - `circuit_01`: derecha 627–715, 838–908, 1.042–1.187, 1.812–1.906, 2.518–2.619, 2.924–3.033 y 3.206–3.411; izquierda 730–834 (salida de la primera curva y vértice de la S, juntos), 1.213–1.339, 1.923–2.025, 2.637–2.743, 2.796–2.904 y 3.448–3.601.
- Medido (TIME TRIAL con el piloto, sin vsync, 1600×900, 40 s, contra el commit anterior en la misma máquina): `circuit_01` 2,27 → 3,08 ms de media, p99 2,78 → 3,70, peor 7,2 → 11,7 en cabina y 16,6 → 17,4 en persecución (ahora tiene piezas y con ellas el perfil de render); Circuit_Tunnel-Test 2,68 → 2,77, p99 3,03 → 3,15–3,33, peor ~42 ms en las dos versiones (ya estaba; causa sin buscar). Todo con el material provisional.
- Trampas: los `.glb` nuevos necesitan su `.import` (`--headless --import`) antes de cargarlos con `GD.Load`; con el material provisional gris la barrera solo se distingue del suelo en vistas bajas.

## Suelo, pianos y barrera: etapa 3, materiales y luz

(spec `docs/circuito-suelo-pianos-barrera.md`, pasa a v1.2 con los cambios de esta etapa): hecha, validada por el usuario jugando.

- Materiales finales de las 5 piezas en `assets/track_kit/<pieza>/materials/` (colores de `Palette` por el metadato `palette`), presets por suelo (`Wetness`, `ProbeIntensity` en la ficha), ola, barrido de chevrons y latido de cresta, y las piezas en la capa de pista. `KitLightPool` se sustituye por `BarrierLightLayout` (luces reales por lado) y `KitLightPatterns` (ola, barrido, latido, parpadeo, difuminado), puros.
- Se aparta de la spec (decisiones del usuario; el detalle, en la spec v1.2):
  - Suelos continuos, sin juntas ni anclajes, más claros y rugosos.
  - Barrera a dos niveles (2,96 m) con dos juntas; `Track.KitBarrierHeight` = 2,96. Su detalle va sobre (s, altura): sobre la UV2 se estiraba en vertical («telón metálico»).
  - Luces de la barrera cada 24 m por lado, enfrentadas, energía 8 y todas encendidas en la vuelta: reales cerca de la nave y pintadas lejos (× 1,5), con parpadeo propio (1,6 s, 72 %). Ventana `dd` de 2 separaciones (con 2,6 entraban a 0,44). Las reales no alumbran la barrera (capa `RealLitLayer`): en su cara son pintadas, alargadas en horizontal (`glow_shape`), porque la real hacía una columna. De 70 a 110 m/s las reales se apagan y las pintadas dejan estela hacia atrás.
  - MSAA 3D 4× en el proyecto, manteniendo los charcos con SSR (SMAA apenas ayudaba con las líneas finas lejanas). Antialiasing especular (Kaplanyan–Hoffman) y detalle que se apaga por huella de píxel en los shaders del kit; el limitador de rugosidad global sigue apagado (mata el carbono de la cabina). La cabina 3D va sin MSAA.
- Medido (`circuit_01`, piloto, sin vsync, 1600×900, 40 s): persecución 3,4–3,6 ms de media, p99 ~4,2; cabina 5,0–5,1, p99 ~5,6–6 (antes de la etapa, 3,08 de media en persecución). La cabina con MSAA costaba 6,5 ms de media; sin él en su `SubViewport`, 4,7; la segunda planta de la barrera suma ~0,3 ms. Picos de 120–140 ms solo en las pasadas con captura (el frame de guardar la imagen).
- Trampas:
  - Con MSAA, el fragmento del borde se evalúa algo fuera del triángulo: en la llama de las toberas `v` pasaba de 1 y `pow(1 − v)` daba NaN, que el glow convertía en manchas blancas (se acota `v`). No era el calor (`hint_screen_texture` funciona con MSAA).
  - Con MSAA + SSR, los tornillos y juntas metálicos de menos de un píxel daban puntos blancos: el desgaste se apaga con `fwidth`.
  - `FloorStyle` en un `.tres` tiene que ir después de la línea `script =` del recurso `TrackDefinition`, o se ignora (y hay subrecursos con su propio `script =` antes).
  - La cámara (C) se lee en `_UnhandledKeyInput`: para cambiarla en una prueba hace falta un `InputEventKey`, no la acción; y durante la cuenta atrás no responde.
  - `run_kit.ps1` desde Bash necesita `powershell -ExecutionPolicy Bypass -File`.

## Suelo, pianos y barrera: etapa 4, reacciones

(spec `docs/circuito-suelo-pianos-barrera.md`, pasa a v1.5 con los cambios de esta etapa): hecha, validada por el usuario jugando.

- Puros nuevos: `TrackVisualSurface` (perfil de 5.1 con tapas, por lado; lo usan las marcas del derrape, el polvo del aterrizaje y el rebote de las chispas), `KerbContact` (pisar y `hit` por nave, como la maqueta: `h += (objetivo − h) · min(1, dt / τ)`) y `KerbShake` (cámara y casco). `Main` lleva 8 `KerbContact` (tu nave en la 0) y escribe el `hit` en la fila 1 de `vectory_ships` (8 × 2). Destello del kit: la más fuerte de cada lado (`BarrierFlash.Strongest`) en `vectory_barrier_flash_left` / `_right` y su luz real en `BarrierFlashLights`. `Main` ya no pasa los destellos con LINQ (array fijo; `RivalField.Flashes` fuera).
- Se aparta de la spec (decisiones del usuario; el detalle, en la spec v1.5):
  - Dos uniformes del destello, uno por lado, en vez de uno (no cabe en un `vec4`).
  - Chispas: rebotan por debajo de 2,96 m, el labio de la barrera de dos niveles, no de 1,48; las que caen por detrás de la barrera (más de 0,55 m) no vuelven. Con la barrera de líneas, sin límite, como siempre.
  - Con los valores de la spec no se veía nada (la barrera ya va muy iluminada): juntas × 8 y 10 m de ancho (spec 2,6 y 7: en persecución quedaban bajo la nave); en el destello el panel se tiñe de naranja, se apaga su brillo azul pintado y emite × 2; franja hacia naranja con × (1 + I); luz real de energía 6 a 2 m de la cara (a 0,3 m quemaba un punto blanco). Ajustables en los materiales (`kerb_gain`, `kerb_width`, `flash_boost`, `flash_amount`, `flash_tint`) y en el Inspector de `Track`.
  - No hay sombra de contacto y el brillo de levitación es del casco: no hay nada que adaptar.
- Medido (`circuit_01`, piloto, sin vsync, 1600×900, 40 s, RACE con los 8): 4,9–5,4 ms de media frente a 5,0–6,7 del commit anterior en la misma máquina (mucho ruido), sin picos nuevos. El piloto pisa pianos (~500–770 frames por pasada).
- Trampas:
  - Con la barrera tan iluminada, subir el brillo del destello solo lo vuelve blanco: hay que cambiar el color (teñir el albedo y quitar el brillo azul), no la intensidad.
  - Una luz real pegada a la cara (0,3 m) satura en un punto.
  - El aviso «7 RIDs of type Texture were leaked» al salir ya salía en el commit anterior.

## Suelo, pianos y barrera: etapa 5, hologramas y luz naranja

(spec `docs/circuito-suelo-pianos-barrera.md`, sección 15.1; pasa a v1.6): hecha, validada por el usuario jugando.

- Inventario: los chevrons pintados eran la pieza puntual `barrier_chevron` (objeto `BarrierPanels` de `barrier_panels.py`, material `M_BarrierPanelsChevron`), colocada por `TrackKitPlanning.Chevrons` desde `TrackPieceDef.CurveChevrons`. Los tres fuera; la ficha de la barrera lleva ahora `CurveHolograms = true`. Al regenerar la barrera, el manifiesto solo pierde ese objeto. La franja y la fila no sabían su lado exterior: se les pasa con dos texturas globales nuevas, `vectory_orange_spans` (tramos) y `vectory_orange_lights` (factor de cada luz de la fila, por lado), una vez al montar.
- Puros nuevos: `CurveOrangeSpans` (tramos y factor `o`) y `HologramLayout` (paneles); `ChevronSpot` lleva su tramo. Godot: `CurveHolograms` (una malla por circuito) con `kit_holo_chevron`. Las luces reales toman su naranja una vez al montar (`TrackLightPool`); las pintadas, con su color por luz (`kit_barrier_glow*` devuelve ya energía × color).
- Se aparta de la spec (decisiones del usuario):
  - **Avisos de curva en todos los circuitos, fijos** (antes solo TEST HILLS tenía uno): `circuit_01` 566–760, 930–1180, 1730–1944, 2438–2720, 2722–2920 y 3202–3452 (curvas de radio ≤ 200 m; la S de la horquilla, dos seguidos con su lado); TEST OVAL 174–424 y 970–1220; TEST HILLS y Circuit_Tunnel-Test 300–530 y 1371–1600. Unos 30 m antes de la curva y 250 m como mucho. La firma no incluye los avisos: no cambia.
  - En carrera no hay niebla de profundidad: el holograma solo lleva el fundido cercano (1–5 m).
- Medido (`circuit_01`, piloto, 1600×900, 40 s): 4,25 ms de media, sin picos nuevos (los de más de 12 ms son las capturas y la carga).
- Trampas:
  - Las sondas de reflejo se capturan una vez al montar: en ellas los hologramas salen quietos; en el reflejo de pantalla, animados.
  - `CurveOrangeSpans.Empty` y una textura de 1 texel vacía cuando no hay tramos: el shader recorre el ancho de la textura.

## Suelo, pianos y barrera: etapa 6, sonido de los pianos (cierre, 0.40.0)

(spec `docs/circuito-suelo-pianos-barrera.md`, sección 15.2; pasa a v1.7 y se cierra): hecha, validada por el usuario jugando.

- Puro nuevo: `KerbRumbleVoice` + `KerbRumbleSettings` (el `KerbVoice` de la maqueta con KS0: golpe por placa, cuerpo y retumbo; sigue el `hit` de `KerbContact`, calla bajo 20 km/h; semilla por nave e índice, `SeedFor`). Tu nave: una en `EngineSynthView`, estéreo hacia el lado del último piano (`KerbContact.Side`), con lowshelf de cuerpo en cabina por canal y sumada al soplido (`WallIn`), así que pasa por `CabinFilter` y el envío del túnel. Rivales: una mono en `RivalEngineSynth`, antes del filtro de distancia, × la capa `RivalKerb` (rkerb); su semilla, con `RivalShip.SoundIndex`. Subgrupo **Pianos** del grupo Sintetizador.
- Se aparta de la spec (decisión del usuario): **volumen 3,0 / 4,0** (persecución / cabina), puesto por el usuario en el Inspector: con 0,45 / 0,60 no se oía (RMS ≈ 0,057 a 200 km/h). La voz recibe km/h, como el soplido, en vez de m/s: mismo resultado.
- Medido (`circuit_01`, piloto, RACE con los 8, 40 s): tu piano suena ~750 frames por pasada y hasta dos rivales a la vez; tiempos de frame iguales que con los pianos callados (6,2–6,4 ms de media, sin picos nuevos).
- Trampas:
  - Los avisos «Engine buffer underrun» del arranque salen igual sin pianos: no son de esto.
  - Tras compilar por fuera, el Inspector no muestra los campos nuevos hasta compilar en el editor.

## Meta y salida: etapas 0 y 1, inventario y Blender

(spec `docs/circuito-meta-salida.md`; pasa a v1.5): hecha, validada por el usuario con capturas.

- Tres scripts nuevos en `art/blender/kit/`: `start_finish_tower.py` (objetos `StartFinishTower` y `StartLights` en el mismo `.glb`), `checkpoint_gantry.py` (`CheckpointGantry`) y `grid_force_field.py` (`GridEmitter`). `kit_lib.py` gana estructuras (`segment_frame`, `prism`, `bar`, `hollow_tube`, `h_beam`, `rod`, `bolt`, `gusset`, `tension_cable`, `railing`, `ladder`, `grate_plane`), `joined_object` (partes con su propio bisel juntadas en un objeto) y en el contrato `own_name` (segundo objeto puntual con nombre propio) y `material_prefixes` (`M_Tower*` + `M_Board*`, `M_Lights*`, `M_Gantry*`, `M_Emitter*`). Rojo del semáforo en `Palette.StartLightsRed`.
- Se aparta de la spec (decisión del usuario): **marcador 1,1 m más bajo** (centro y = 8,3) porque chocaba con la franja y los travesaños del brazo; tirantes en pares a z = ±0,22 hasta travesaños bajos en su x. Spec y maquetas, corregidas (v1.5). Elegido por mí: energías y alcances de los `L_*`, franjas y bandeja de cables cortadas en el ventanal, travesaños de cabeza del pórtico.
- Medido: torre 35.492 + semáforo 11.952 triángulos (≤ 60.000), pórtico 33.090 (≤ 35.000), emisor 902 (≤ 1.500). `--drop` hace fallar el contrato; dos ejecuciones de todo el kit, mismo `.glb`.
- Trampas:
  - Tras el bisel, las UV cambiaban en el último bit de una ejecución a otra: las partes biseladas de `joined_object` llevan su función de UV (cuarto valor) y se recalculan desde la posición.
  - Los pernos dentro de las cartelas biseladas duplicaban los triángulos del pórtico (68.000): van en una malla sin bisel.
  - La rejilla de la pasarela es un plano con recorte: en Godot (etapa 3) necesita material sin culling.

## Meta y salida: etapa 2, montaje

(spec `docs/circuito-meta-salida.md` v1.5): hecha, validada por el usuario jugando (manual 4–6).

- Las cuatro fichas (`start_finish_tower`, `start_lights_f1`, `checkpoint_gantry`, `grid_force_field`) llevan `AutoPlace` (`KitAutoPlace`: meta, checkpoints o puestos) y se colocan solas en todos los circuitos, detrás de las de `Pieces`, verticales; `Track.FindCheckpoints` va ahora antes de `ValidateKit`. Puro nuevo `StartFinishLayout` (cordón del brazo, plan, campos y avisos); Godot `GridForceFields` (placa de cada puesto, solo en RACE, `Track.ShowGridFields`). `KitVisuals` gana `finish_gate`, `checkpoint_gates`, `start_lights` y `grid_marks`; `TrackElements` no hace lo sustituido.
- Se aparta de la spec:
  - El campo va a 4,4 m del centro de una VECTOR en su puesto (`GridFieldReferenceNose` = 4): 0,4 m delante del morro de todas, porque todas dejan el morro en el mismo sitio. Los emisores toman la altura de la superficie en su lateral.
  - `TrackPieceDef.RealLights = false` en las cuatro: sus `L_*` no encienden luces reales (spec 12), y si no, se mezclaban con la fila de la barrera en `TrackLightPool`.
  - Hasta la etapa 4: campo provisional azul aditivo que se oculta en el GO; semáforo nuevo apagado y sin paneles de tiempo en los pórticos (la cuenta y el sector, en el HUD).
- Medido: ningún aviso en los cuatro circuitos (pórticos: 3, Tunnel-Test 2). `circuit_01`, TIME TRIAL con el piloto, sin vsync, 1600×900, 40 s: 2,40 ms de media, p99 3,2–3,5, peor 7,4–13,5; el commit anterior 2,39–2,45, p99 3,4–3,8, peor 6,7–23,2. Sin frames lentos nuevos.
- Trampas: los puntos de luz de cualquier pieza puntual entraban en `BarrierLightLayout` como si fueran de la barrera.

## Meta y salida: etapa 3, materiales y luz

(spec `docs/circuito-meta-salida.md` v1.5): hecha, validada por el usuario jugando (manual 7–12).

- Materiales de las cuatro piezas en `materials/` de cada una, con colores nuevos en `Palette` (`KitStructureDark`, `KitPanelLight`, `KitGraphite`, `KitGlass`, `KitGrate`, `KitReflector`, `Screen*`, `GridField`…). `kit_emissive` gana el patrón 6 (franjas: brillo UV.x, ola UV.y con `kit_meta_wave`, `alpha_orange` para cian / naranja por la máscara A) y el 7 (lámparas por columna, `lamps_on`, apagadas hasta la etapa 4); `kit_composite`, barniz y luz interior del cristal. Shaders nuevos `kit_grate` (rejilla recortada por las dos caras, de lejos entera y oscurecida para no centellear), `kit_screen` (textura × brillo, varias muestras de lejos porque el `SubViewport` no tiene mipmaps) y `force_field` (5.2, con `vectory_time`: se congela en pausa).
- Pantallas: puros `TextFit` (6.2), `StartFinishBoardModel` (3.3) y `CheckpointBoardModel` (6.2–6.4); Godot `KitScreens` + `KitScreenCanvas`, un `SubViewport` 2D por pantalla que solo se repinta al cambiar lo que enseña. El cartel central se duplica por pórtico; los laterales son comunes. `Main` pasa vuelta, posición y tiempos con `Track.SetKitPlayer` (en TIME TRIAL, sin posición y con el récord como BEST).
- Se aparta de la spec: la punta naranja del brazo queda con su brillo 2,2 aunque en captura deslumbra (el usuario la da por buena).
- Medido: `circuit_01`, TIME TRIAL con el piloto, sin vsync, 1600×900: 2,21–2,30 ms de media, p99 2,9–3,3; el commit anterior 2,17, p99 3,1. Peores frames sueltos de 15–19 ms en los dos.

## Meta y salida: etapa 4, reacciones y sonido (cierre, 0.41.0)

(spec `docs/circuito-meta-salida.md` v1.5): hecha, validada por el usuario jugando (manual 13–16). Cierra la spec.

- Puros en `StartFinishReactions.cs`: `KitFlash` (f = (1 − t/d)²), `BoardCountdown` (READY, 5…1, GO), `GridFieldGo` (5.3), `CheckpointPassModel` (6.3), `FinishCrossCue` (soplo y arpegio) y `FinishCheerModel`; `CheckpointIdleModel` en `ScreenModels.cs`. Godot: `StartFinishKit` (`piece_flash` y `piece_flash_tint` por instancia en las mallas de la torre y los pórticos, `lamps_on` del semáforo), `FinishCheers` (panel holográfico bajo el brazo, shader `kit_holo_cheer`, mensajes en una textura dibujada una vez). Sonido en `Audio/TrackSfx.cs`: se calcula una vez en un hilo al montar (~0,7 s, reverb por convolución FFT como `ConvolverNode`) y se mezcla en la entrada de lo de fuera de `EngineSynthView` (filtro de cabina y túneles). Los rivales avisan de cada pórtico con `RivalCar.CheckpointCrossed`.
- Se aparta de la spec (decisiones del usuario):
  - **Meta sin destello blanco**: al completar vuelta un rival sale un ánimo holográfico grande bajo el brazo (LET'S GO!!, FASTER!!, GO GO GO!!, CHEER UP, DON'T GIVE UP!; nunca el mismo dos veces seguidas; cada vuelta lo sustituye, 2,5 s) y la torre destella en su color. Tu vuelta: destello naranja suave (0,35), sin mensaje. Nada al salir de la parrilla.
  - Paso por el pórtico, **5 s**. En reposo, en lugar de CHECKPOINT n, **LAP con el cronómetro de tu vuelta** (a la décima: se repinta ≤ 10 veces por segundo) y **RECORD** (la mejor vuelta guardada del circuito, de TIME TRIAL o RACE).
  - Volúmenes sobre la maqueta: × 4, la telemetría × 10 (su nivel medio es una quinta parte del de los demás).
  - **Fuera la cuenta atrás del HUD en RACE** (`Hud.SetStartSequence`): la hacen el semáforo y el marcador. En TIME TRIAL sigue READY?/GO!.
- Medido: `circuit_01`, 1600×900, sin vsync, RACE: 4,9–5,6 ms de media, frames de más de 9 ms 37–155; el commit anterior 5,3–5,6 y 124–178 (ruido entre pasadas). TIME TRIAL ~2,4 ms; los picos sueltos salen igual sin el cronómetro ni el panel de ánimos.
- Trampas:
  - Los cantos del campo de fuerza tenían UV (0, 0) y quedaban como contorno tras el corte del GO: UV por la posición en la placa.
  - Sumar 0,1 s sesenta veces da 5,999…: los tests de tiempos avanzan con un solo `Update`.

## Señal de cresta: etapas 0 y 1, inventario y montaje

(spec `docs/circuito-cresta.md` v1.0, rama `feature/circuit-crest-band`): hecha, validada por el usuario jugando (manual 1–3).

- Inventario: solo TEST HILLS tiene `CrestWarnings` (996,3), y esa `s` es la cima del perfil (20 m, pendiente ~0°, sin peralte): el labio. El tramo naranja de la barrera y el cruce no cambian: `LineCrossingDetector` va por la muestra más cercana en planta, así que cuenta también en el aire.
- Primera pieza del kit **sin `.glb`**: `TrackPieceDef.Scene` (escena propia; el registro la acepta sin manifiesto y `TrackKitBuilder` no la monta). Se coloca sola con `KitAutoPlace.Crests` y la monta `CrestBands` (hijo de `Track`); la orientación, las celdas y los avisos están en el puro `CrestBandLayout`. Su `Replaces` es la clave nueva `crest_beacons_lines`.
- Los avisos de la franja cuentan la meta y los checkpoints aunque no sean del kit; la franja no entra en los de `StartFinishLayout.Check`.
- Trampas: en `unshaded` Godot pinta con `ALBEDO`; `EMISSION` no sale.

## Señal de cresta: etapa 2, material

(spec `docs/circuito-cresta.md` v1.0): hecha, validada por el usuario jugando (manual 4–7).

- Shader `crest_band` (variante E de la maqueta) y el puro `CrestBandModel` (fase acumulada, ritmo de 0,5 a 2,4). La fase de cada franja va como `instance uniform` en sus dos capas; el paso de tiempo sale de `TrackElements.Time`, así que se congela en pausa. Tu `s` llega por `Track.SetKitShip`.
- Se aparta de la spec: **sin niebla** (`fog_disabled`), como los hologramas del kit: en carrera no hay niebla de profundidad.
- Medido (capturas con sonda): desde 200 m antes la franja no se ve, porque la parte final convexa de la subida la tapa; aparece hacia los 60 m.

## Señal de cresta: etapa 3, reacciones y sonido (cierre, 0.42.0)

(spec `docs/circuito-cresta.md` v1.0): hecha, validada por el usuario jugando (manual 8–11). Cierra la spec.

- `CrestBandModel` gana el destello y la onda (4.4); `CrestBands` los pasa como `instance uniform` solo mientras duran. Los cruces salen del detector de siempre por la muestra del labio (`Track.CrestBandIndices`): `RaceSession.CrestLineCrossed` para tu nave y `RivalCar.CrestCrossed` para los rivales; los fantasmas, nada.
- Stab: `TrackSfxSynth.Stab` (`TrackSfxKind.Stab`), calculado en el banco con los demás y mezclado con lo de fuera de tu nave. Volumen `Main.CrestStabVolume` = **4** (el mismo × 4 de los sonidos de meta), validado de oído por el usuario.
- Medido: con una sonda en RACE en TEST HILLS (piloto, 8 naves), el destello sale al cruzar. El rendimiento, sin conclusión: entre pasadas, con la franja oculta o visible, la media va de 5,9 a 9,2 ms y los frames de más de 9 ms de 115 a 2.092; lo mide el usuario en la cresta.
- Trampas: `KerbRumbleTests.Mix_does_not_allocate` falló una vez en la pasada completa y luego pasa siempre (inestable, ajeno a esta spec).

## Túnel 2.0: etapas 0 y 1, inventario y Blender

(spec `docs/circuito-tunel-wipeout.md` v2.0, rama `feature/circuit-tunnel-wipeout`): hechas; la 1, validada por el usuario con capturas.

- Inventario (lo que la spec suponía y no es así): `KitAutoPlace` solo coloca puntuales; `TrackKitBuilder` mete los `L_*` de las piezas por tramos en la fila de la barrera, y esas luces solo alumbran `RealLitLayer` (ni barrera ni naves); el fundido de 0,25 s ya no existe (la ventana `w` de `BarrierLightLayout`); ningún shader del kit lee texturas (trim sheet, rótulo) ni tiene latido o respiración; `H` = 11 está en `EngineSynthView.TunnelHeight`; la validación de `Tunnels` vive en `Track.ValidateElements`, no en `TunnelData`; el túnel de Circuit_Tunnel-Test cae en 5 trozos del kit, no en 4; `Palette.TunnelOuter` ya existe con otro valor. Quedan 10 dudas para las etapas 2 y 3.
- Tiempos de referencia del túnel viejo (Circuit_Tunnel-Test, piloto, sin vsync): a 1600×900, 0 frames de más de 16,7 ms en cabina y persecución, dentro y fuera, peor frame ~11 ms en la meta; a 2560×1440, 3 frames lentos en persecución fuera del túnel (19–24 ms en s 345, 477 y 1425), ninguno dentro.
- Se aparta de la spec (decisiones del usuario): **sección entera** en el `.glb` (no media sección reflejada), para que la placa de sector, las tapas de registro y el rótulo no salgan en espejo; el montaje la coloca una vez y el lado de cada luz sale de su x. La **placa de sector** sube a la primera fila de la cara inclinada derecha (en la pared la tapaba la barrera); su texto, de pie y con los «›››» hacia −z, como la maqueta.
- El manifiesto lleva `section` (5 puntos, perímetro 63,962, aristas, `whole`) y `apex` 14,8, que el C# aún no lee. `kit_lib` gana `manifest_extra`, `pending_colors` (`TunnelLight` aún no está en `Palette`) y `checks` por pieza, opcionales.
- Medido: módulo 19.940 triángulos, bocas 1.180 y 990, baliza 188 (límite 200); juntas < 1e-4 m; dos ejecuciones, mismo `.glb`.
- Trampas: regenerar otra pieza del kit cambia la fecha `exported` de su manifiesto; si no cambia nada más, se devuelve.

## Túnel 2.0: etapa 2, montaje

(spec `docs/circuito-tunel-wipeout.md` v2.0, rama `feature/circuit-tunnel-wipeout`): hecha y validada por el usuario jugando.

- Fichas `tunnel_wipeout` (tramos, `Replaces = tunnel_panels`, sin luces reales) y `tunnel_wipeout_beacon` (puntual), las dos con `KitAutoPlace.Tunnels`; materiales provisionales. La pieza es de sección entera: se coloca una vez como lado derecho y el lado de cada luz sale de su x ya doblada. La baliza de la izquierda va sin reflejar (+x hacia fuera por la izquierda); las puntuales que ya había (derecha o Ambos) no cambian.
- Se aparta de la spec (decisiones del usuario): **sin rótulo** en la boca de entrada (no le gusta): fuera del script de Blender (caja y cara `M_TunnelSign`), del `.glb`, de la ficha y del código; no hay `TunnelSignModel` ni `TunnelSigns`, y la prueba 5 desaparece. El manifiesto queda con 10 materiales. **Sondas** por trozos de 100 m contados desde la boca de entrada, no por la rejilla del kit.
- Medido: boca de entrada 990 triángulos (antes 1.180). `circuit_01`, TEST OVAL y TEST HILLS, al píxel contra el commit anterior con los dos suelos: iguales (diferencias de 1 nivel en ≤ 14 px, el mismo ruido que entre dos ejecuciones del mismo código). Circuit_Tunnel-Test carga sin avisos nuevos.
- Trampas: el suelo se sortea en cada carrera (`new System.Random()`), así que una comparación al píxel tiene que fijarlo: la sonda carga el `TrackDefinition` con `GD.Load` y le pone `FloorStyle` antes de cambiar de escena (Track lo lee de la caché).

## Túnel 2.0: etapa 3, materiales y luz

(spec `docs/circuito-tunel-wipeout.md` v2.0, rama `feature/circuit-tunnel-wipeout`): hecha y validada por el usuario jugando, con los valores de partida.

- Materiales del túnel con la biblioteca del kit y colores nuevos en `Palette` (`TunnelPanel`, `TunnelPanelSector`, `TunnelGap`, `TunnelChannel`, `TunnelMouth`, `TunnelSkin` —la piel exterior: `TunnelOuter` es del túnel viejo— y `TunnelLight` = `KitBarrierGlow` hacia blanco 0,55, ≈ #AEC4FF). El "cian del juego" de las líneas es `KitBarrierGlow` (azul), no el cian de la maqueta.
- Patrones nuevos en `kit_emissive`: 8 cometas, 9 latido (velocidad y frecuencia de `Track`, las de `TunnelBeat`), 10 respiración y 11 seguidilla; `I = anim_base + anim_amp · p` en el material, con las cifras de la tabla 5.2 sin tocar.
- Se aparta de la spec: la **trim sheet** entra en `kit_paint` como opción (`trim_on`, apagada en los demás materiales; con ella, A = tono y el bisel R aclara × 1,35 en vez de dejar ver metal). La luz real que **entra en el grupo** lo hace en rampa (de 20 a 16 m por delante; la fórmula tal cual la encendía de golpe con w 0,61) y la que sale, también; los valores de la prueba 13 no cambian. El **cambio barrera → túnel** se reparte en los primeros y últimos 10 m del tramo (`TunnelLightGroupFade`): las luces de la barrera se apagan y las pintan los shaders, como con el difuminado por velocidad, y las 8 pasan al túnel con energía 0 (el fundido de 0,25 s ya no existía). Ambiente: `AmbientLightEnergy` y `BackgroundEnergyMultiplier` del entorno sobre una base guardada.
- Valores finales (los de partida): energía 6, alcance 30 m, caída cuadrática (las de la barrera siguen en 1), tramo de `a − 40` a `b + 25`, latido 0,3, ambiente × (1 − 0,9u), cielo × (1 − 0,8u).
- Medido (Circuit_Tunnel-Test, piloto, 1600×900, sin vsync): dentro del túnel, media 3,4 ms en persecución y 5,0 en cabina (+0,5 ms frente a la etapa 2), peor frame 4,8 y 6,4 ms, ningún frame de más de 16,7 ms; sin picos al entrar ni al salir. `circuit_01`, TEST OVAL y TEST HILLS, al píxel contra la etapa 2 con los dos suelos: iguales (≤ 2 niveles en píxeles sueltos).
- Trampas: la cámara se cambia en `Player._UnhandledKeyInput`, así que una sonda tiene que mandar un `InputEventKey` (C), no la acción `camera`. La maqueta carga three.js de un CDN: abierta como archivo no monta; servida con `python -m http.server` en `127.0.0.1`, sí. La copia del morro en cabina duplica el entorno al montarse: no recibe la bajada de ambiente.

## Túnel 2.0: etapa 4, sonido y limpieza (cierra la spec, 0.43.0)

(spec `docs/circuito-tunel-wipeout.md` v2.0, rama `feature/circuit-tunnel-wipeout`): hecha y validada por el usuario jugando y de oído.

- Sonido: el alto del techo sale de la pieza (`KitManifest.Section.Apex`, 14,8 → `Track.TunnelApex` → `Player.SetupTunnelSound` → `EngineSynthView.SetupTunnels`), con 11 m sin pieza; `TunnelFx.CeilingHeight` y `CeilingDelay` (dc 0,0863 s). Fuera la constante `EngineSynthView.TunnelHeight`. Los rivales no tienen `TunnelFx` propio: nada que cambiar.
- Limpieza (con permiso del usuario): fuera `TunnelBuilder`, `TunnelBender`, `TunnelData` y `TunnelManifest` (solo los usaba el túnel viejo; la validación de `Tunnels` vive en `Track.ValidateElements` / `TrackElementValidation`), `assets/tunnels/`, `art/blender/tunnel_panels.py` (y su `.blend` y capturas en `art/blender/out/`), `TunnelPanelsTests`, los colores viejos de `Palette` (`TunnelCyan`, `TunnelBlue`, `TunnelWhite`, `TunnelEdge`, `TunnelShell`, `TunnelFrame`, `TunnelOuter`), `TrackElements.BuildTunnels`, `TunnelGlow` y `TunnelStripMax`, la clave `KitVisuals.TunnelPanels` con el `Replaces` de la ficha y la UV2 del túnel en `TrackBender` (`KitBend.Tunnel`). Las pruebas de `TunnelBeat` que solo estaban en `TunnelPanelsTests` pasan a `TunnelLightTests`.
- Ajuste a ojo del usuario: las venas (`M_TunnelLine`) se veían poco: base 1,3 → 2,6 y cometas 3,2 → 6,4, mismo color.
- Medido: los 4 circuitos, al píxel contra la etapa 3 con los dos suelos: iguales (≤ 1 nivel en 4 px).

## Pilotos de carril en el suelo Wipeout HD (0.43.1)

(spec `docs/circuito-pilotos-wipeout.md` v1.0, rama `feature/floor-wipeout-lanes`): hecha y validada por el usuario jugando.

- `floor_wipeout.py`: módulo de 8 a 10 m y los pilotos del suelo A copiados tal cual (`M_FloorWipeoutLane`, `seam_free`); 240 → 344 triángulos por módulo. Material `M_FloorWipeoutLane.tres` en `floor_wipeout.tres`. Sin desviaciones de la spec.
- Inventario: nada dependía de los 8 m; manchas y grano del suelo van sobre UV2 (`s`, x), no sobre el módulo.
- Medido: con el suelo A, los 4 circuitos iguales al píxel (≤ 1 nivel en ≤ 13 px). Con el Wipeout HD solo cambian los pilotos y su luz, más píxeles sueltos en la línea del borde y el pie de la barrera por el teselado del módulo nuevo (invisible). `circuit_01`, piloto, sin vsync, 1600×900: persecución 1,8 ms de media y peor frame 6,3 ms, igual que antes; cabina 2,4–2,5 ms, sin frames de más de 16,7 ms.
- Trampa: para medir lo que no son los pilotos, la sonda los tapa con un material invisible en el primer frame, antes del primer render.

## Luz base y escenografía: etapas 0 y 1, ambientaciones (0.44.0)

(spec `docs/circuito-luz-ambiente.md` v1.1, rama `feature/track-ambience`): hechas y validadas por el usuario jugando.

- Etapa 1: `TrackAmbience` y los 5 `.tres` en `circuits/ambience/`, `AmbiencePicker` / `AmbienceResolver` y la fila `CONDITIONS` de SELECT CIRCUIT (`ConditionsSelector`), `RaceAmbience` (entorno propio de la carrera: cielo `ambience_sky.gdshader`, sol o luna con PSSM de 2 cortes hasta 300 m, ambiente y reflejos del cielo, niebla de profundidad, exposición, tonemap y glow), globales `vectory_track_lights` y `vectory_fog`, `wet_all` en `kit_composite` para mojar el Wipeout HD con lluvia.
- Decisiones del usuario que se apartan de la spec: CONDITIONS empieza en **NIGHT**, no en RANDOM. A/D y ←/→ cambian la ambientación solo con la fila CONDITIONS marcada; en las demás, el circuito, como antes. Los **cascos sí cambian**: reflejan el cielo de la ambientación y pasan por el tonemap (`SetUpWorldReflections` y `ApplyAmbient` ya no tocan el entorno de carrera); se ajustan con `HullLights` (×2 de noche, ×1 de día), y el usuario los ve igual que antes. Sin `vectory_track_lights` (exentos con `track_lights_exempt`): semáforo, túnel (venas, líneas, boca, balizas y sus 8 luces reales), holograma de meta y `kit_screen`. Fuera la rejilla azul de referencia de la carrera. **Tonemap ACES** (visto bueno con capturas). El sol del atardecer (`d3`), ×3 (`SunEnergy` 6,6): con el de la maqueta las sombras casi no se veían.
- Decisiones técnicas: la dirección del sol va por uniforme del cielo y no por `LIGHT0_DIRECTION` (bajar el sol en el túnel no rehace el radiance); nubes quietas en el pase del cubemap; la niebla apaga también los aditivos (hologramas, cresta, campo de fuerza) con `vectory_fog`, porque la de Godot les sumaría su color; la copia del morro en cabina tiene un entorno propio, como el de antes, en vez del duplicado del de carrera; los colores de cada ambientación van en su `.tres` (un `.tres` no puede leer `Palette`). El brillo pintado de la barrera va, como sus luces reales, × TrackLights^1,5.
- Calibrado contra la maqueta, midiendo el cielo por elevación (escalas en `RaceAmbience`; los `.tres` guardan los de la maqueta, salvo el sol de `d3`): sol × 1/π; ambiente = 1 + AmbientEnergy / π, aporte del cielo 1 / energía, `AmbientGroundMix` 0,25; ACES con exposición × 0,926 y blanco 16 (como el de three.js); sombras: split 0,15, bias 0,04, normal bias 1,2, blur 1, mezcla de cortes.
- Medido (sin vsync, 1600×900, piloto, suelo A; referencia de la etapa 0: persecución 1,8–2,0 ms y cabina 2,4–2,7 ms, con 1–6 frames de más de 8,3 ms y 0–2 de más de 16,7 ms por toma de 20 s, que incluye la salida lanzada): con las sombras del sol, de +0,04 a +0,1 ms en `circuit_01` y Tunnel-Test, en n1, n2 y d2; 0–1 frames de más de 8,3 ms y ninguno de más de 16,7. El cielo no rehace el radiance cada frame (Quality y Realtime, iguales).
- Trampas: el `fract(sin(dot))` de la maqueta da cortes rectos en las nubes en Godot (el compilador reordena la suma de la celda): hash entero. `GameSession.Mode` es estático en C#: una sonda en GDScript no puede poner TIME TRIAL. La maqueta 5 se captura con Edge sin ventana, servida en `127.0.0.1`.

## Luz base y escenografía: etapa 2, lluvia y estrellas (0.44.1)

(spec `docs/circuito-luz-ambiente.md` v1.1, rama `feature/track-ambience`): hecha y validada por el usuario jugando.

- Estrellas (n1) y lluvia (n2) de la maqueta en `RaceWeather`, que solo se monta si la ambientación las lleva. Las semillas son las de la maqueta (rng Park–Miller, `MockupRandom`). PARTICLES manda los trazos (1.200 / 3.200 / 5.000) y cambia en vivo: la malla lleva siempre 5.000 y el shader recorta por índice. Dentro del túnel no llueve (1 − u). Van en la capa 14, que no ven las sondas de reflejo.
- En qué se aparta de la spec: las estrellas son cuadrados de 1,6 px abiertos en el vertex shader, no puntos (con D3D12, `POINT_SIZE` no cambia el tamaño). La lluvia lleva la niebla de la ambientación (`vectory_fog`, como los hologramas). Las semillas de la lluvia van de −8 a 34 m (la maqueta, de −6 a 34) para que el reparto sea uniforme desde el primer frame. Decisión del usuario: a velocidad, el desenfoque radial de TUNNEL VISION estira las estrellas en trazos, y se queda así.
- Medido: sin medida fiable; la máquina iba cargada y hasta d2 salía unas tres veces más lento que la referencia. En tomas emparejadas, n2 en HIGH de +0,6 a +1,4 ms y n1 de +0,2 a +0,8 ms frente a d2, dentro del ruido. El usuario no ve tirones y da la etapa por buena sin repetir la medida.
- Trampa: la lluvia cae con `vectory_time`, que solo escribe `TrackKitUniforms`; un circuito sin piezas del kit la dejaría quieta (hoy todos las tienen por la meta).

## Luz base y escenografía: etapa 3, ciudad, anclajes y polvo (0.44.2)

(spec `docs/circuito-luz-ambiente.md` v1.1, rama `feature/track-ambience`): hecha y validada por el usuario jugando.

- Ciudad B por código (`CityGenerator`, puro, y `RaceScenery`): 900 edificios en un disco de 2,6 km centrado en la caja en planta del trazado (los 4 circuitos caben de sobra; `circuit_01`, esquina a 1.042 m), cuerpos por MultiMesh en 8 porciones con `city_facade`, máquinas y antenas aparte, balizas y polvo como cuadrados de cara a la cámara (`ambience_sprite`), neones (`city_neon`) y anclajes (`ambience_anchor`). Semilla: `TrackDefinition.CitySeed` (ya existía; fuera de la firma) o FNV-1a del id. Capa visual 15, fuera de las sondas: el suelo mojado no refleja las torres. Sin sombras propias; recibe las del sol.
- En qué se aparta de la spec: bajo la caja + 80 m el límite de 100 m incluye máquinas y neones (edificios de 30 a 151 m, sin antenas), y cuenta la planta entera del edificio, no su centro. PARTICLES en MEDIUM deja el 75 % del polvo (la spec solo da LOW y HIGH); el recorte va por un rango repartido (`fract(i · 0,618)`), no por índice, para no quitar el final de la vuelta. Lo aditivo (balizas, anclajes, polvo) se apaga con `vectory_fog`. Ventanas, neones, balizas y polvo con los valores de la maqueta, sin calibrar (el hormigón de d2 sale casi blanco: etapa 4).
- Decisión del usuario: en d1, dentro del túnel la luz de la niebla baja como el cielo (`TrackAmbience.TunnelFogFollowsSky`, solo en d1). Con la niebla tan cerrada, si solo bajaba el cielo la ciudad vista por la boca salía más clara que el fondo, como invertida.
- Medido (piloto, sin vsync, 1600×900, `circuit_01`, con otros programas abiertos; con y sin escenografía alternando en la misma sesión): +0,13 a +0,29 ms de media en n2 y d2, persecución y cabina; los frames lentos y los picos, iguales con y sin.
- Trampas: los subagentes pueden dejar archivos en CRLF (pasó con `arquitectura.md`, `RaceAmbience.cs` y un test): revisa con `file` antes del commit. Las capturas de la sonda con reloj real frenan el juego; para cazar un punto concreto del circuito, `--fixed-fps 60`.

## Luz base y escenografía: etapa 4, cierre (0.44.3)

(spec `docs/circuito-luz-ambiente.md` v1.1, rama `feature/track-ambience`): hecha y validada por el usuario jugando. Spec cerrada.

- Calibrado de la ciudad contra la maqueta, con capturas del juego (persecución y la vista aérea de la maqueta, sonda temporal) y de la maqueta en el navegador, midiendo la luminancia lineal de la zona de ciudad. Lo demás (cielo, sol, niebla, pista) ya estaba calibrado en la etapa 1 y no se toca.
- `TrackAmbience.CityConcrete` (hormigón × esto, solo de Godot): d2 0,5 y d3 0,55; el resto 1. De día salía 1,4 (d2) y 1,75 (d3, por el sol × 3) veces más clara que la maqueta; ahora d2 1,0 y d3 1,3 (el resto, por el fondo).
- `TrackAmbience.CityGlow` (resplandor de noche, solo de Godot): n1 y n2 1, el día 0. Halo de cada ventana encendida que se apaga hacia el hormigón de su celda (`halo_gain` 1,5, caída 9 por celda, media de lejos 0,043). Decisión del usuario: la ciudad de noche, más cerca de la maqueta pero **con el hormigón casi negro**; un fondo gris en todas las fachadas (probado) la dejaba casi blanca y se quitó (`base_gain` 0). Desde arriba sigue más oscura que la maqueta: los huecos entre edificios los llena su bloom.
- Trampa: abrir el glow (niveles 6 y 7) casi no cambia nada: el modo Screen de Godot satura y no reparte como el bloom aditivo de la maqueta (umbral 0,82, después de la niebla); y tocarlo cambiaría la pista. Por eso el halo va en el shader de la ciudad.
- Trampa: comparar con la maqueta a otra resolución engaña: con su lienzo más pequeño las ventanas pasan antes a la media (fwidth) y la fachada se ve como un gris azulado uniforme.
- Cierre de la spec: `escenografia.md` obsoleta, catálogo «En el juego», `selector-circuito.md` 1.1 con la fila CONDITIONS.

## Atmósfera: etapas 0 y 1, inventario, exposición y ambiente (0.45.0)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando.

- Luz «nueva» de la tabla 2.2 en los 5 `.tres`, con las escalas de siempre. Campos nuevos de `TrackAmbience` (grupo «Atmósfera») con fuerza y densidad a 0 y la LUT sin asignar hasta sus etapas; suavidad de viñeta, tamaño de grano y altura de niebla ya con los de la tabla. F3 / Mayúsculas + F3 (`AtmosphereCompare`, `AtmosphereBaseline`, `AtmosphereDebug`), ajuste en vivo en `RaceAmbience` y `WorldStyle.SetScale` para el glow. Decisiones técnicas: al volver a NUEVA no queda ninguna capa apagada; Mayúsculas + F3 en ACTUAL no hace nada; el texto sale tras el primer F3.
- Inventario: la niebla de altura de Godot va también en modo profundidad, con la fórmula de la spec (fuera del `if` del modo); no hay que recalibrar. Los 7 shaders con `vectory_fog` llevan cada uno su copia de `fog_keep` (ningún `.gdshaderinc`). El `ColorRect` de TUNNEL VISION no se oculta nunca: la lectura de pantalla ya se paga hoy.
- Barrera de d2 (persecución, cara iluminada, luminancia lineal apagando una cosa cada vez): sol 28 %, reflejo del cielo 25–30 %, ambiente 12–16 %, luces de pista 13 %, SSIL ≈ 0 (apagado, +3 %), sondas de reflejo 0. Bajar `AmbientEnergy` mueve poco (el 1 del ambiente del cielo domina, como en la maqueta, que solo toca el hemisferio); lo que baja la barrera es la exposición: −24 % con la luz nueva.
- LUT: Godot lee la LUT 3D con la coordenada tal cual, sin medio texel de margen, en sRGB recortado y después del tonemap (como la maqueta). Con las PNG de la spec (texel k = k/31) la neutra cambia hasta 4/255 casi en toda la imagen. Decisión del usuario: LUT de 32 con el script corregido a (k + 0,5)/32; la neutra pasa en d2 y en n1 solo sube los negros por debajo de 4/255 (las LUT reales no lo notan: hunden los negros). Así, la LUT real cuadra con la función de la maqueta: d2 a 2/255 en el 99,9 %, n1 hasta 8/255. Orientación de la tira correcta (prueba R↔B: el cielo de d2 sale naranja). Importar sin pérdidas y sin mipmaps (por defecto, Lossy).
- Medido, referencia (sin vsync, piloto, `circuit_01`, dos tomas de 20 s; las capturas salen a 2560×1440 por el escalado de Windows): persecución 2,64–2,73 ms y cabina 4,34–4,37 ms de media en n2 y d2, con 1–3 frames de más de 8,3 ms y 0–2 de más de 16,7 por toma.
- Trampas: `RenderingServer.GlobalShaderParameterGet` no vale fuera del editor (da error y no devuelve el valor). La tecla C simulada con `InputEventAction` no llega a `Player._UnhandledKeyInput`: hace falta un `InputEventKey`, y la vista inicial sale de los ajustes. Pillow está en el site del usuario: con `python -I` no se encuentra. Al salir, «7 RIDs of type Texture were leaked» ya salía antes de esta spec.

## Atmósfera: etapa 2, etalonaje con LUT (0.45.1)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando.

- `tools/make_atmosphere_luts.py` con el muestreo centrado (texel k con la entrada (k + 0,5)/32, también la neutra); las 5 LUT y la neutra en `circuits/ambience/lut/`, importadas como `Texture3D` (`3d_texture` → `CompressedTexture3D`, Lossless, sin mipmaps, 32 × 1 cortes). Las PNG de `docs/circuito-atmosfera-lut/` son el material original (k/31) y ya no coinciden con las del juego. Etalonaje siempre puesto en el entorno de carrera; F3 ACTUAL y «NO LUT» pasan a la neutra con Grade 1.
- En el juego, con las LUT importadas: la neutra deja d2 igual (2/255 en el 99,9 %) y en n1 sube solo los negros más hondos (hasta 4/255); la LUT real cuadra con la función de la maqueta (d2 a 2/255, n1 hasta 8/255).
- Decisión del usuario (5.3, con capturas A y B en las 5): **opción A**, la cabina 3D con la misma LUT y Grade que la carrera (`RaceAmbience.SetCockpitEnvironment`, que `Main` registra al montar y con cada `ViewChanged`). La copia del morro sigue sin etalonaje: la `NoseCamera` tiene ahora su entorno gemelo (antes compartía el de la cabina; con ambientación manda el de `ShipHull3D`). Sin bordes raros en los halos de las pantallas.
- Trampas: Godot aplica la LUT también a los píxeles transparentes de la cabina, que se suman al mundo en mezcla premultiplicada; con la neutra (negro → 4/255) queda un velo de ~4/255 en toda la pantalla con F3 ACTUAL o «NO LUT». Las 5 LUT reales llevan el negro a 0; ojo con una LUT futura que levante los negros o con `GradeContrast` < 1. En `--headless`, `Texture3D.get_data()` sale vacío: para comprobar una textura hay que correr con ventana. Entre dos ejecuciones con `--fixed-fps 60` el suelo no sale igual al píxel: compara solo dentro de una misma ejecución o fuera del suelo.
- Trampa: el grupo de ajuste en vivo como `[Export]` acababa guardado en `Main.tscn` al tocarlo en el Inspector local (donde además no hace nada: `Build` lo pisa). Ahora lo declara `RaceAmbience._GetPropertyList` con uso Editor y sin Storage: solo aparece con el juego en marcha, en el árbol remoto. `_ValidateProperty` no sirve: el script no es `[Tool]` y el editor no lo ejecuta.

## Atmósfera: etapa 3, viñeta y grano (0.45.2)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando.

- Viñeta y grano al final del shader de `TunnelVisionView` (capa 1), con uniformes: sin pasada ni shader nuevos. La viñeta reutiliza la distancia ya corregida por el aspecto del shader (la `d` de la spec) y no la multiplica TUNNEL VISION. Grano por celda de `grain_size` px con `FRAGCOORD`, 24 cambios por segundo con `TIME` (vivo en pausa) y el hash entero de `ambience_sky`; el desplazamiento por cuadro de la spec (17,31, 41,77) va ×100 en enteros. Fuerzas de la tabla 2.2 en los `.tres`. `RaceAmbience.SetScreenView` (como la cabina) le pasa lo de `ApplyAtmosphere`: F3, «NO VIGNETTE», «NO GRAIN» y ajuste en vivo.
- FILM GRAIN en SETTINGS · EFFECTS (ON por defecto, después de COCKPIT SHAKE); con OFF el shader recibe 0 (`ActiveSettings.GrainStrength`), al momento y también en pausa. Un `settings.json` de antes da el aviso «effects.filmGrain missing» y queda en ON.
- Medido (piloto, sin vsync, `circuit_01`, n2 y d2, persecución y cabina; bloques alternos de 10 s con y sin, en la misma sesión y repetidos en orden inverso): unos +0,01 ms; los frames lentos y los picos caen en los mismos tramos del circuito con y sin.
- Trampa: al medir por bloques alternos en una misma vuelta, el tramo del circuito pesa más que el efecto (salía «más rápido con»); hay que repetir con el orden invertido y cruzar por tramo.

## Atmósfera: etapa 4, niebla de altura (0.45.3)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando.

- `fog_height` = `Track.LowestSurfaceY` + `HeightFogHeight` (`AmbienceLighting.HeightFogWorldY`; `RaceAmbience.Build` recibe la cota) y `fog_height_density` con las densidades de la tabla 2.2, en `ApplyAtmosphere` (F3 CURRENT y «NO HEIGHT FOG», densidad 0; ajuste en vivo). Manto en `circuit_01` a −32…−72 m y en TEST HILLS 8 m más abajo (cota −10).
- Los 7 shaders con `vectory_fog` llevan `fog_keep(d, y)`: 1 − max(profundidad, 1 − exp(min(0, (y − altura) · densidad))), con la Y de mundo (los del kit la sacan en el fragment con `INV_VIEW_MATRIX`; anclajes, polvo, balizas y lluvia, por varying). Globales `vectory_fog_height` y `vectory_fog_height_density`, los escribe `RaceAmbience` y los pone a 0 en su `_ExitTree`; a 0 el menú y el selector se ven igual.
- Capturas con y sin en las 5, `circuit_01` y TEST HILLS, persecución y cámara alta (la orbital F4 no pasa de 30 m): desde arriba la ciudad se hunde en el manto, la pista nunca entra y los anclajes se apagan hacia abajo; en persecución casi no se nota.
- Medido (piloto, sin vsync, `circuit_01`, n2 y d2, persecución y cabina, bloques de 10 s con y sin, invertidos por vuelta y cruzados por tramos de 150 m): de −0,03 a +0,004 ms; sin frames lentos ni picos nuevos.
- Trampa: una sonda C# que escribe números con `$"{x:F3}"` sale con coma decimal (cultura del sistema): un CSV así se rompe; usa `CultureInfo.InvariantCulture`.

## Atmósfera: etapa 5, cierre (0.45.4)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando. La spec sigue abierta por la etapa 6.

- Valores finales: los de la tabla 2.2 tal cual (luz, viñeta, grano y niebla de altura); el usuario no ha retocado nada en vivo y las LUT no se regeneran. Cabina 3D con etalonaje (opción A, etapa 2).
- Fuera F3, Mayúsculas + F3 y sus acciones, `AtmosphereCompare`, `AtmosphereBaseline`, `AtmosphereDebug` y la luz de `AtmosphereValues` (`AtmosphereLight`, `WithLight`). `ApplyAtmosphere` aplica el ajuste en vivo tal cual; la LUT neutra solo queda para una ambientación sin LUT. Se queda el grupo de ajuste en vivo; la línea `[Atmosphere]` de F11 pasa a `TuningLabPanel` (`Ambience`).
- Comprobado al píxel contra 0.45.3 (`circuit_01`, n2 y d2, persecución y cabina): igual salvo el suelo de d2, que ya cambia entre dos ejecuciones de la misma versión (los reflejos en pantalla).
- Cierre: fila «Atmósfera» en el catálogo, FILM GRAIN en `settings.md` (v1.2).

## Atmósfera: etapa 6, coste gráfico y túnel en d3 (0.45.5)

(spec `docs/circuito-atmosfera.md` v1.0, rama `feature/track-atmosphere`): hecha y validada por el usuario jugando. **Spec cerrada.**

- Coste frente a 0.44.3 (`circuit_01`, piloto, sin vsync, 1600×900, las 5 en persecución y cabina, una toma de 44 s por versión en orden alterno, tiempo de GPU por viewport con `ViewportSetMeasureRenderTime`): de −0,12 a +0,10 ms en frame y GPU, ruido; frames de más de 16,7 ms iguales. GPU ~3,9 ms en persecución; la cabina suma ~2 ms en sus SubViewports, como antes. La atmósfera no sube el consumo; si se nota, viene de antes de esta spec.
- Túnel en d3 (ya pasaba en 0.44.3): el casco y las alas salían naranjas porque dentro seguían reflejando el cielo del atardecer (× 0,2 en el túnel, pero muy brillante en el horizonte); las sondas solo reflejaban en las piezas. Probado en el mismo frame: ni el sol ni la LUT. Arreglo: las sondas interiores del túnel (`Track.AddProbe`, `interior`) reflejan también en `HullLayer` y `RivalLayer`; las de la pista siguen solo en el kit, así que fuera nada cambia. Al entrar, el casco cambia en 2–4 frames (antes ~6, siguiendo u).
- Se quedan, por decisión del usuario, las manchas naranjas de las paredes del túnel en d3: son las sondas del túnel reflejando la boca al atardecer, no el sol.
- Trampas: entre dos ejecuciones con `--fixed-fps 60` la imagen puede salir distinta (las bolas del petardeo, el suelo); compara al menos dos tiradas de la misma versión antes de culpar a un cambio. Una sonda que debe compilar en dos versiones lee lo nuevo por nombre (`Get` / `Set`).

## Postes de luz: etapas 0 y 1, inventario y Blender

(spec `docs/circuito-postes.md`, pasa a v1.1; rama `feature/track-posts`): hechas, validadas por el usuario con las capturas. El juego no cambia.

- Decisiones del usuario tras el inventario (spec, 0.4): en A, C y E la **base va aparte y se inclina con la pista**, con el poste vertical (a 25° la placa de E quedaba 6 cm en el aire); el pórtico, solo en pista plana y con radio de 140 m o más; 260 m sin postes tras la cresta en los cuatro tipos, aceptando que con boost, pegado al borde, se atraviese un brazo.
- Inventario: vuelo en TEST HILLS con el piloto, las tres naves: despega de 63 a 75 m antes de la cresta y aterriza hasta 243 m después (BLADE), 9,3 m de altura; con boost, calculado, hasta unos 390 m. En carrera no hay ninguna luz posicional con sombra. En cabina el casco está oculto: la sombra de tu nave solo saldrá en persecución. Capas libres en el mundo: 3–10 y 16–19.
- `light_posts.py`: siete objetos en un `.glb` (`PostMast`, `PostHalo` y `PostLedArm` con su `…Base`, y `PostGantry` entero), poste y base con el mismo origen. `kit_lib.write_manifest` escribe `spot_angle` y `direction` si el punto los lleva; el C# aún no los lee. Colores `KitPost*` en `pending_colors`.
- Se aparta de la spec (validado): brazo de E de 0,44 a 0,32 × 0,40; brida inclinada en el zócalo de C; la cuna del halo va por fuera y hacia arriba, para no tapar la luz desde la pista; el filo azul de A, a y = 12,95.
- Medido: triángulos (poste + base) A 4.454, B 13.866, C 4.960 y E 3.526; A, B y C, a menos de 140 del límite. Unión a ±25° sin huecos (no se probó la pendiente a lo largo). Dos ejecuciones, mismo `.glb`; `checkpoint_gantry`, `start_finish_tower` y `barrier_panels`, iguales.
- Referencia de tiempos, en la spec (0.4).
- Trampas:
  - Medir con `--audio-driver Dummy` mete picos falsos de ~17 ms unas 12 veces por segundo: hay que usar el audio real y silenciar el bus.
  - Para la etapa 2: `kit_provisional` mezcla hacia el naranja de la cresta con la máscara A, que en los postes vale 1; y en `kit_emissive` los patrones de 8 en adelante son del túnel.

## Postes de luz: etapa 2, montaje (0.46.0)

(spec `docs/circuito-postes.md` v1.1, rama `feature/track-posts`): hecha, validada por el usuario jugando.

- `PostStyle` y `PostExclusions` en `TrackDefinition` (fuera de la firma), `Track.ForcePostStyle`, cuatro fichas `post_*.tres` (`TrackPieceDef.BaseObject`: la base), el puro `LightPostLayout` y el nodo `LightPosts` (MultiMesh por lado y trozo de 400 m, capas 16 y 13). No entran en `KitPlacements` y sus `L_*` no los lee nadie hasta la etapa 3. Materiales provisionales.
- Salen los de la tabla 4.6: `circuit_01` 88 mástiles, TEST OVAL 36 halos, TEST HILLS 44 brazos LED y Circuit_Tunnel-Test 15 pórticos.
- Medido (`circuit_01`, RACE con el piloto, persecución, sin vsync, 1600×900, con y sin postes por tramos de 100 m y fases invertidas): +0,07 ms de media en n2 y en d2, dentro del ruido (IC 95 %: de −0,18 a +0,34), sin frames lentos de más. En cabina, sin medir. Con `ForcePostStyle = None`, el mundo igual que antes.
- Trampas:
  - Bloques de tiempo A B B A en una sola vuelta daban de +0,3 a +1 ms: era el tramo del circuito, no los postes. Hay que alternar por tramo de s y repetir con la fase invertida.
  - En una sonda `SceneTree`, los hijos que crea `Track._Ready` aún no existen al acabar `_initialize`: hay que buscarlos en `_process` y comprobar que el cambio se aplica (una medida salió comparando lo mismo con lo mismo).
  - El radio del pórtico va muy justo en `circuit_01` (139,5 m en un sitio): una curvatura redondeada al metro cambia el recuento.
  - `Mast` es el valor por defecto de `PostStyle`: Godot puede quitar su línea del `.tres` al guardarlo.

## Postes de luz: etapa 3, materiales y luz real (0.46.1)

(spec `docs/circuito-postes.md` v1.1, rama `feature/track-posts`): hecha, validada por el usuario jugando.

- Materiales de 5.1 (una lente por tipo), colores `KitPost*`, patrón 12 de `kit_emissive` con `anim_min` (1,0 en C), `PostLight` y `PostBeam` en `TrackAmbience` con los valores de la tabla 5.2, global `vectory_posts`, `LightPostLights` (puro) y `LightPostPool` (6 focos, 2 con sombra).
- **Calibrado** (n1, suelo A, luminancia lineal): E = 135 mástil, 94 pórtico, 106 halo y 102 brazo LED, los cuatro a 0,025 en el centro del charco. A da ×1,67 sobre el suelo junto a una luz de la barrera, medido con el poste apagado (encendido también aclara ese suelo: ×1,12 de media). Caída `decay` 1,6 y penumbra 1,5 en Godot, por la maqueta: la spec no las fija.
- E y la ventana se leen al montar: cambiarlas en el Inspector pide reiniciar la carrera. `PostLight` sí va en vivo.
- Medido (`circuit_01`, postes y luces, con y sin, por tramos): persecución +0,14 ms en n2 y +0,18 en d2; cabina n2 +0,28 con mucho ruido (IC 95 %: de −0,23 a +0,79), a repetir en la etapa 4. Sin frames lentos de más.
- A la vista: de noche la barrera junto a un poste queda casi blanca (se suma la «bombilla», ver 10.1); en d3 la luz de los postes es la más corta; con el mástil, la sombra de tu nave casi no se ve desde el centro de la pista.
- Trampas:
  - Las sondas de reflejo capturaban los focos de la salida: los nodos de luz van en la capa visual 14 (la de la lluvia), que las sondas no ven.
  - El cambio a la luz con sombra cae en el primer paso ya dentro de los 30 m, con la opacidad casi a 0, no a 0 exacto. No se nota.
  - Si se acerca `PostCurveSpacing` por debajo de 30 m o se alarga la ventana, pueden faltar luces y un poste no alumbra, sin aviso (`LightPostLights.Unserved`).
  - El suelo A varía mucho por los charcos de agua (0,011–0,036): hay que calibrar con la media de varios sitios.
- Sin comprobar por las pruebas automáticas: la sombra de un rival bajo un poste y `vectory_posts` a 0 en el menú (solo se vio el menú igual).

## Postes de luz: etapa 4, luz pintada y haz (0.46.2)

(spec `docs/circuito-postes.md` v1.1, rama `feature/track-posts`): hecha, validada por el usuario jugando.

- `LightPostPaint` (puro), `post_pool.gdshader` (charco pintado) y `post_beam.gdshader` (haz), en trozos de 400 m como los postes. El charco usa la misma ventana que las luces reales (`LightPostLights.Window`): donde entra la real, sale el pintado. El pórtico lleva 4 charcos y 4 haces.
- **Se aparta de la spec**:
  - Fuerza del charco: 0,32 era unas 6 veces la luz real en el suelo mojado. Queda en `PostPoolStrength` 0,09, `PostGantryPoolStrength` 0,055 y `PostPoolDryGain` 2,4 para el suelo seco.
  - El centro del charco va donde el eje de la luz toca la pista, y la malla lleva filas y columnas de más en los pianos.
  - `PostBeamCap` 0,25: tope del haz, entre sus dos caras.
  - Haces mucho más bajos, a petición del usuario al verlos en el juego (después del commit de la etapa): `PostBeam` 0,05 en n1, 0,10 en n2, 0,06 en d1 y 0,04 en d3. Con el 0,80 de la maqueta en n2, media altura del cono llegaba al tope y quedaba plana, como un cono sólido.
- Medido con todo lo de los postes, con y sin, por tramos (límite +0,6 ms): `circuit_01` +0,16 (n2) y +0,18 (d2) en persecución, +0,20 y +0,21 en cabina; `circuit_tunnel_test` menos de +0,1, con más ruido (IC 95 % de hasta +0,90) y sin medir la cabina en d2. Frames de más de 16,7 ms en 16 carreras: 9 con postes y 6 sin ellos.
- Límites: el humo lejano detrás de un haz lo tapa; el charco se ensancha un poco al encenderse la luz real, que cubre más de 19,5 × 15 m.
- Trampas:
  - Cada cuadro del charco se parte por su diagonal más alta: con la otra, quedaba hasta 1,25 cm por debajo de las tapas del piano izquierdo.
  - El coste se mide alternando por tramos de 100 m con la fase invertida. Por bloques dentro de una vuelta salía de +0,3 a +1 ms, y era el tramo de pista.
- Sin comprobar por las pruebas automáticas: la sombra de un rival bajo un poste, humo, chispas y fuego reales delante de un haz, y BLOOM a 0 desde SETTINGS (solo simulado).

## Postes de luz: cierre, la barrera sin «bombillas» (0.46.3)

(spec `docs/circuito-postes.md` 10.1, rama `feature/track-posts`): hecha, con la intensidad elegida por el usuario jugando. Cierra la spec.

- **Decisión del usuario**: con los postes había demasiadas luces, así que las redondas de la barrera se quitan del todo (código, shaders y `L_BarrierGlow` de la pieza). Sin ellas quedaba todo bastante oscuro: ahora alumbra el labio. Deja sin efecto la fila de luces de `circuito-suelo-pianos-barrera` (4.5), con su parpadeo y su estela.
- `kit_lip_glow`: luz pintada y continua sobre el panel, el borde del suelo y los pianos, hasta 16 m, naranja en curvas y crestas. `Track.BarrierLipLight` = 2, elegido entre 0, 0,5, 1, 2 y 4. `glow_amount` del panel, de 0,7 a 0,2: con 0,7 se quemaba y tapaba la franja y los chevrones.
- `TrackLightPool` solo lleva las luces del túnel y no se crea en los circuitos sin él.
- Medido contra la versión anterior (n2, carreras alternas): persecución 5,6 ms frente a 6,5 en `circuit_01` y 6,7 frente a 7,2 en `circuit_tunnel_test`; cabina 7,4 frente a 7,6 (8 pasadas). Entre pasadas de la misma versión hay hasta 3 ms: no se ve coste de más, pero no se descarta un cambio pequeño.
- Límite: el labio solo alumbra los bordes; el centro de la pista entre postes sigue oscuro de noche.
- Trampa: las sondas de reflejo capturan una sola vez; si se cambia la luz del labio en marcha, los reflejos no se enteran.
- Sin comprobar por las pruebas automáticas: la entrada y la salida del túnel en marcha, el destello de un choque sobre la luz nueva y el rendimiento en las demás ambientaciones.

## Luz sobre naves: etapa 1, sol, postes y luces propias (0.47.0)

(spec `docs/circuito-luz-naves.md` 2, rama `feature/ship-lighting`): hecha, validada por el usuario jugando.

- La luz principal de los cascos hace de sol o luna en carrera: fija en el mundo, con la dirección y el color de la ambientación y energía `HullSun`; se apaga en el túnel. No se usa el sol de la pista porque al atardecer la barrera taparía las naves con 34 m de sombra. Los postes y el destello de choque alumbran también los cascos, tuyos y de los rivales.
- **Ajuste por el usuario**: el contraluz naranja de siempre, con las luces propias más bajas, parecía un sol donde no lo había, también en el túnel. En carrera va con el color del cielo (`AmbientSky`), sin brillos, y se apaga en el túnel. Menú, selector y copia del morro en cabina siguen igual.
- `HullSun` / `HullLights`: n1 1,45 / 1,15; n2 1,6 / 1,2; d1 1,15 / 0,8; d2 1,1 / 0,7; d3 1,3 / 0,7. De noche las propias no bajan a la mitad justa: BLADE se perdía entre postes.
- Medido en `circuit_01`, media de las 3 naves vistas por detrás: entre postes, 71 % del brillo de 0.46.3 en n1 y 69 % en n2 (el mínimo de la spec era 70); bajo un poste, +60 y +65 % sobre entre postes. Quemado, menos del 0,5 %.
- Coste, alternando dentro de la misma carrera (persecución, antes del ajuste del contraluz, que no añade luces): n2 +0,18 ms (IC −0,38 a +0,75) y d2 +0,09 (−0,35 a +0,50), sin más frames lentos.
- Trampa: comparar carreras distintas daba +2 ms falsos; el coste de una luz se mide alternándola dentro de la misma carrera.
- Sin comprobar por las pruebas automáticas: el destello de un choque sobre el casco y el coste en cabina.

## Luz sobre naves: etapa 2, el labio en los cascos (0.47.1)

(spec `docs/circuito-luz-naves.md` 3, rama `feature/ship-lighting`): hecha, validada por el usuario jugando.

- 9 `OmniLight3D` sin sombra que solo tocan cascos: 2 en tu nave, una por barrera, y 1 por rival, en su barrera más cercana y a la mitad. Azul, o naranja en la barrera exterior de las curvas y en las crestas, con el fundido de la franja.
- **Se aparta de la spec**: `HullLipEnergy` 10 en vez de 15 (de noche y pegado a la barrera, HAMMER se velaba) y `LightSpecular` 0,25 (sin sombra, la luz cruza la nave y con el entero salían destellos en las toberas del lado contrario).
- Coste, alternando dentro de la misma carrera (persecución, parrilla completa): n2 +0,11 ms (IC −0,12 a +0,36) y d2 −0,04 (−0,51 a +0,43), sin más frames lentos.
- Límites: en BLADE se nota poco, por oscuro; desde atrás el costado casi no asoma; en los rivales es muy discreta.
- Arreglo aparte, antes de esta etapa: la cúpula de VECTOR parpadeaba. El cristal y su pasada camaleón eran transparentes, a la misma distancia y con la misma prioridad, y Godot los ordenaba según el ángulo. **Regla**: una pasada transparente sobre otro material transparente lleva siempre `RenderPriority` mayor. Sin comprobar: la perla y el camaleón de la pintura con la nave dañada, que podrían empatar con la pasada del daño.
- Trampa: tras `Respawn` la nave parpadea translúcida también parada; las capturas de cascos hay que hacerlas en un frame opaco.

## Luz sobre naves: etapa 3, sombra de contacto (0.47.2)

(spec `docs/circuito-luz-naves.md` 4, rama `feature/ship-lighting`): hecha, validada por el usuario jugando.

- Un plano por nave (tuya y rivales) con la silueta de su casco, con los valores de la spec: opacidad 0,95 (× 0,75 de día), se va a 9 m y mide el doble a 5 m. Sustituye a la sección 8 de `efectos-8-luces`.
- **Añadido a la spec**: el shader acerca el plano 0,25 m a la cámara, solo en profundidad (en pantalla no se mueve), para que el suelo no asome por los extremos en las hondonadas.
- El orden de dibujo va por `SortingOffset` (−150.000: tras los charcos de los postes, −200.000, y antes de los haces, −100.000). Con `RenderPriority` negativa saldría antes que los charcos.
- La posición sale de la nave dibujada, no del punto de superficie, que puede ser del paso anterior (1,7 m a 100 m/s).
- Coste, alternando dentro de la misma carrera (persecución, parrilla completa): n2 +0,06 ms (IC −0,08 a +0,20) y d2 +0,06 (−0,21 a +0,32). Frames de más de 16,7 ms: n2, 7 con y 8 sin; **d2, 14 con y 7 sin** (de unos 6.000). Seguramente es azar: **repetir en la etapa 5 con más tomas**.
- Sin comprobar por las pruebas automáticas: la vista de cabina.

## Luz sobre naves: etapa 4, cabina (0.47.3)

(spec `docs/circuito-luz-naves.md` 5, rama `feature/ship-lighting`): hecha, validada por el usuario jugando.

- 4 luces espejo sin sombra en el mundo de la cabina: 2 de paso (postes o túnel) y 2 del labio. Se colocan en los ejes de la cámara de la cabina, así que cada una entra desde donde se ve por el cristal. También dan en la copia del morro. Solo se actualizan en vista de cabina.
- **Ajustes respecto a la spec, vistos en capturas**: el pórtico lleva además × `CockpitGantry` 0,6 (sus dos luces casi doblaban el brillo de la cabina de BLADE); el túnel usa `CockpitTunnel` 8 en vez de `CockpitPass` 0,25 (caen con el cuadrado de la distancia y no se veían); el labio lleva también el factor de la nave.
- De día apenas se nota: los postes alumbran muy poco.
- Coste en vista de cabina, alternando dentro de la misma carrera: n2 +0,02 ms (IC −0,67 a +0,76), frames de más de 16,7 ms 8 con y 8 sin. d2, primeras tomas: +0,15 ms (−0,23 a +0,62), 29 con y 3 sin, 28 de ellos en una sola toma; repetido con 4 tomas: +0,06 (−0,10 a +0,22), 10 con y 12 sin. No parece cosa de las luces.
- **Sin explicar**: en una toma de d2, un parón único de unos 0,6 s al empezar la segunda vuelta. No salió en ninguna otra; **vigilarlo en la etapa 5**.

## Luz sobre naves: etapa 5, medida y cierre (0.47.4)

(spec `docs/circuito-luz-naves.md` 7 y 8, rama `feature/ship-lighting`): cerrada. No cambia nada del juego.

- Coste de postes en los cascos, labio, sombra de contacto y cabina juntos, alternando dentro de la misma carrera (parrilla completa, 1600 × 900, 4 tomas de 45 s por caso; el sol del casco no entra, porque no añade luces). Límite, +0,5 ms:
  - `circuit_01`: persecución n2 +0,22 y d2 +0,21; cabina n2 +0,20 y d2 +0,19.
  - `circuit_tunnel_test`: persecución n2 +0,13 y d2 +0,09; cabina n2 +0,15 y d2 +0,14.
- Frames de más de 16,7 ms, sumando los 8 casos: 106 con y 106 sin. Sombra de contacto sola, d2: +0,04 ms, 11 con y 16 sin; lo de la etapa 3 era azar.
- El parón de 0,6 s de la etapa 4 no ha vuelto a salir en 36 tomas. Sin causa conocida.
- **Falso tirón en la meta**: en las 36 tomas, y ya en las de 0.46.3, salía un frame de 21 a 37 ms al cruzarla. No es del juego: al completar vuelta, `GD.Print` escribe dos mensajes seguidos y, con la consola leída por una tubería (`| grep`), la escritura se queda esperando. Arrancado sin tubería, 14 cruces sin rivales a 5 ms como mucho, y 4 vueltas con la parrilla completa a 13,8 junto a la meta. La comparación con y sin luces sigue valiendo (caía igual en las dos), pero los frames lentos reales son menos. El parón de 0,6 s de la etapa 4 puede ser lo mismo; sin demostrar. Sin probar: lanzado desde el editor.
- Capturas, casco visto por detrás, media de las 3 naves: bajo un poste, +53 % sobre entre postes en n1 y +56 % en n2. Quemado bajo el poste, 0,8 % en n1 y 1,5 % en n2 (límite 2); HAMMER sola, con pintura blanca, 2,6 % en n2.
- Trampa: para capturar cascos tras `Respawn`, poner `Player.RespawnBlinkOpacity` a 1 desde el script; así no salen translúcidos. La persecución no centra la nave: medir con el recorte sobre el casco.
- Sin comprobar por las pruebas automáticas: el destello de un choque sobre el casco.

## Faros: etapa 1, luz en el suelo (0.48.0)

(spec `docs/luces-faros.md` 2, rama `feature/ship-headlights`): hecha, validada por el usuario jugando. De momento los faros van siempre encendidos, también de día.

- Cada nave, la tuya y los rivales, pinta una mancha de luz en el suelo: un `Decal` que solo suma emisión, en la capa 2 (la de las piezas del kit), 36 × 75 m, `PoolEnergy` 0,07. Parpadea con el daño, se apaga con la nave atravesable y se atenúa al volar.
- Los focos de antes, sin añadir ninguno, van a `SpotEnergyScale` 1/15 (antes 1/220) y con el borde más suave (`SpotEdge` 0,5): dan la textura del suelo cerca del morro y alumbran barrera y túnel.
- **Descartado**: alumbrar el suelo solo con los focos, aun subiéndolos 5 u 8 m. Es casi negro y la luz le llega de lado: con energía 150 apenas se nota.
- La mancha tiene que ser ancha: en persecución la nave tapa casi todo lo que hay delante. La primera, de 22 × 44 m, casi no se veía.
- Comprobado con capturas: noche, lluvia y día, parrilla con 8 naves, túnel, y cuestas, peralte y salto de TEST HILLS.
- Pendiente: en el túnel de día, con BLADE, se nota poco (etapa 2); medir el coste con las 8 naves (etapa 3).
- Trampa: `Player` lee la tecla de cámara en `_UnhandledKeyInput`, así que desde un script hay que mandar un `InputEventKey` (C), no un `InputEventAction`.

## Faros: etapa 2, modos, tecla L y túneles (0.48.1)

(spec `docs/luces-faros.md` 3, rama `feature/ship-headlights`): hecha y validada por el usuario.

- `Headlights` (puro), uno por nave: automático (cortas de noche y dentro de los túneles, apagadas de día) o lo elegido con la L, que manda hasta el final de la carrera. Los rivales, siempre en automático y sin largas.
- Largas: otra mancha, de 26 × 150 m (`HighPoolEnergy` 0,18), solo en tu nave, y focos a 45 m con × 5 de energía. Con 0,12 apenas se distinguían de las cortas.
- De día, la mancha va × `PoolDayGain` 2. Con 4, el suelo del túnel quedaba de color arena con VECTOR. Con BLADE sigue siendo suave, sobre todo en `d3`.
- Manchas y haz siempre visibles, a 0 si van apagados, para no compilar nada en plena carrera. Los focos sí se ocultan. Sin medir todavía: el peor frame al encender de día (etapa 3).
- SETTINGS: fila LIGHTS. **Una acción nueva que falta en el archivo ya no borra las teclas del jugador**: si otra acción usa su tecla, toma la primera letra libre (`KeyBindings.MoveIfTaken`). Antes, dos acciones con la misma tecla devolvían todas a las de serie.
- Trampa: tras un F10, el casco y las luces nuevos pueden no llamarse `Hull3D` ni `WorldLights`, porque el nodo viejo aún está. Desde un script, buscarlos por su contenido (`HighBeamPool*` solo está en tu nave), no por el nombre.
- Otra vez `Handle is not initialized`: dos veces en una sonda, en `GD.Load` del casco de un rival (`ShipHull3D.LoadModel`), con dos juegos a la vez. La carrera siguió bien. Causa sin conocer.

## Faros: etapa 3, medida y cierre (0.48.2)

(spec `docs/luces-faros.md` 4, rama `feature/ship-headlights`): hecha y validada por el usuario. Spec cerrada.

- **Los focos que se mueven son lo caro**, no las manchas: con 2 o 4 por rival, los faros costaban +1,06 ms en cortas y +0,76 en largas (n1, persecución), casi todo de CPU. Ya estaban antes de esta spec. Manchas, +0,11; largas, +0,03; haces, +0,11.
- Cada rival lleva ahora un solo foco, centrado y con la luz de todas sus lentes (`ShipSpots.Merge`; ángulo medio según la luz de cada una). Sustituye, en los rivales, a los focos de `efectos-8-luces` 7.4. Tu nave no cambia, y los haces siguen siendo uno por lente.
- Después, todos los faros frente a ninguno: +0,26 a +0,28 ms (±0,05) en `circuit_01` n1 y `circuit_tunnel_test` n2. Frames de más de 16,7 ms: 3 de 14 141 con faros, 0 de 14 831 sin ellos. El ángulo de HAMMER se estrechó después de medir.
- Encender de día, con la L o al entrar en el túnel: sin tirón.
- **Cómo medir**: con bloques de 1,5 s el ruido era de ±0,5 ms. Vale con bloques de 0,4 s en orden ABBA, sin los 4 primeros frames de cada uno, y dos tomas con la fase contraria, para comparar los mismos tramos.
- Sin comprobar bien con capturas: un HAMMER y un VECTOR rivales juntos y de cerca.

## Faros: arreglo del corte en las cuestas (0.48.3)

(spec `docs/luces-faros.md` 2 y 3, rama `feature/ship-headlights`): hecho y validado por el usuario.

- En una cuesta, la luz de las largas se cortaba en seco: la caja del `Decal` medía 16 m de alto y la pista se salía por arriba. En TEST HILLS se separa hasta 20 m del plano de la nave en largas y 12 en cortas.
- Ahora el alto sale del largo de la mancha y de la pendiente máxima de 15° (`HeadlightPool.BoxHeight`: 40 m en cortas, 80 en largas), con un fundido hacia arriba y abajo (`PoolSlopeFade` 0,3). En llano se ve igual; en los saltos, algo más tenue.
- Coste frente a la caja de antes: −0,07 ms en `circuit_01` y +0,08 en TEST HILLS (±0,08).
- Límite: si un circuito cruza dos tramos a distinta altura, los faros pueden alumbrar el de arriba o el de abajo (hasta 40 m en largas). Hoy no hay ninguno.
- Trampa: la L, como la C, solo responde a un `InputEventKey`; con un `InputEventAction` no hace nada y la prueba parece buena.

## Idle de las naves: etapas 0 y 1, inventario y bocas de sustentación

(spec `docs/naves-7-idle.md` 1 y 2, rama `feature/ship-idle`, sin subir versión hasta la etapa 2): hechas, validadas por el usuario con el informe y las capturas. Las bocas van apagadas: ni llama, ni luz, ni movimiento.

- Inventario, acordado para las etapas siguientes:
  - El fantasma graba la rotación de la nave dibujada (`Player.ShipRotation`): hay que darle la de sin idle.
  - La física coloca el casco a 60 Hz: el idle se suma en `_Process`, sobre la pose que deja el paso.
  - El 35 % de cabina, en `Cockpit.ApplyCamera`: la cámara de cabina no cuelga de `_ship`. La persecución sigue a la física, así que el vaivén se ve entero.
  - La sombra de contacto sigue el vaivén solo en horizontal; se queda así.
  - Vapor, sistema propio (el shader del humo de daños no se funde con el suelo). Con las cifras de la spec, la parrilla pide unas 1.480 bocanadas (estimado) y el tope es 1.200: los rivales, la mitad.
  - Calor, un plano por nave y solo en las cercanas: lee la pantalla y puede borrar el vapor de detrás.
  - En parado suenan también el rugido y la firma de cada nave; la firma no sale en la spec: se decide de oído en la etapa 5.
- **Bocas**: `lift_nozzle.py`, a radio 1, la llama cada casco con `build_lift()` solo desde su `main()`, así que la copia del morro no las lleva. Unos 4.700 triángulos por boca, unos 18.700 más por nave; sin medir el coste (etapa 2).
- **Concreta o aparta de la spec**: se abre hueco en la piel bajo el collar (si no, taparía la boca); el faldón de la tabla 2.2 no incluía los 2 cm metidos en la piel; las piezas `Lift_*` no van en el contrato de cada casco, salen de la lista `lift` del manifiesto; `ShipLightCatalog` se salta el tipo `lift` (ni realce ni titileo); garganta en reposo a 0,01. El collar de BLADE toma el color de panza de cada pintura.
- **Aceptado por el usuario**: en HAMMER las traseras cortan el final de los patines; en VECTOR la franja de las alas se corta alrededor de la boca; las bocas no se queman con el daño.
- Parrilla parada antes del idle (1600 × 900, orientativo): `n2`, 6,3 ms en persecución y 6,8 en cabina; `d2`, de 5,6 a 9 y de 6 a 7,5, con mucha diferencia entre tomas. El coste se medirá encendiendo y apagando el idle en la misma carrera.
- **Trampa**: el hollín y el metal azulado van en el color por vértice (`COLOR_0`). Godot lo importa pero no lo aplica: hay que poner `VertexColorUseAsAlbedo` al cargar (`ShipHull3D.ApplyManifest`). Sin eso la boca sale de metal liso y parece correcta.
- Trampa: para sacar otra nave en una sonda, F10 (`lastShipDesignId` no vale si se arranca `Main.tscn` directamente).

## Idle de las naves: etapa 2, movimiento (0.49.0)

(spec `docs/naves-7-idle.md` 3 y 4, rama `feature/ship-idle`): hecha y validada por el usuario jugando.

- `IdleProfile` (ficha de cada nave), `IdleMotion` (vaivén, correcciones y tirones, daño, apagado de 40 a 140 km/h) y `LiftState` (estado de cada boca, listo para las etapas 3 y 4; aún no se dibuja). Ajustes en el Inspector de `Player`, grupo «Idle»; los rivales leen los de tu nave.
- **Se aparta de la spec (4.1)**: el idle no se suma a la pose de la nave, mueve dentro de ella el casco, el wireframe y las llamas (`Spaceship.SetIdle`). Los focos, las luces en pista, las manchas de los faros y las estelas se quedan quietos. Quien necesite el casco dibujado usa `DrawnTransform` / `HullTransform`; lo que cuelgue de `Spaceship` y deba flotar, `IdleTransform` (el petardeo). El fantasma graba la pose sin idle.
- Los rivales solo escriben la pose cuando el cambio llega a verse desde la cámara (`IdlePose.IsVisibleChange`).
- Bocas: collares, campanas y fondos van juntos en 3 piezas por nave (`Lift_Housing`, `Lift_Bell`, `Lift_Inner`), sin sombra propia; suelta solo queda la garganta de cada boca (`Lift_XX_Glow`).
- De la maqueta y no puesto, porque la spec no lo dice: el empujón extra de BLADE al corregirse, el morro que baja con el daño y el tirón que además ladea.
- Lateral de BLADE, hasta 6,5 cm: es lo que da la fórmula, aunque pase de los ±5 cm.
- **Coste** (parrilla parada, 8 naves, 1600 × 900, idle encendido frente a apagado, bloques de 0,4 s en ABBA): `n2`, +0,40 ms en persecución y +0,72 en cabina; `d2`, +0,44 y +0,19. Las bocas, menos de 0,1 ms. El límite de +0,8 es de toda la spec: de noche en cabina casi no queda sitio para las etapas 3 y 4.
- **Trampa**: mover la nave entera costaba de +2,3 a +2,6 ms en persecución. Con las luces y los decals quietos se iba buena parte, y sin mover el casco, casi todo: es CPU, no GPU; la explicación más probable es que Godot rehace qué luz toca a cada pieza. Cada pieza suelta del casco y cada luz que se mueve cuenta.
- Tests: `SettingsTests` y `TunnelVisionFxTests` van en la misma colección, porque las dos cambian `ActiveSettings`, que es estático, y en paralelo fallaban a ratos. `LightPostLightsTests.Update_DoesNotAllocate` falló en 2 de 4 pasadas completas y suelto pasa; causa sin confirmar, sin tocar.
- Sin comprobar con sonda: TIME TRIAL.

## Idle de las naves: etapa 3, thrusters (0.49.1)

(spec `docs/naves-7-idle.md` 5.1 a 5.3, rama `feature/ship-idle`): hecha y validada por el usuario jugando; después pidió acortar las llamas.

- `LiftFlame` (reglas puras: potencia, largo, brillo y luz), `NearestShips` (los 3 rivales con luz y calor) y `LiftThrusters` (un `MultiMesh` por nave con todas sus llamas, más una luz y un plano de calor por nave, que no se mueven con el idle). En el Inspector de `Player`, grupo «Idle»: `IdleFlame`, `IdleLight` e `IdleHeat`. `IdleFlame` a 0 apaga llama y garganta, no la luz ni el calor.
- **Se aparta de la spec (decisión del usuario)**: la llama mide la mitad (`LiftFlame.LengthScale`), también el tope: como mucho 0,8 m y la mitad de lo que queda hasta la pista. Brillo, garganta, luz y calor no cambian.
- **Concreta la spec**: el tope de largo incluye el titileo; el núcleo es una segunda capa; el color medio sale de mezclar los dos de la ficha; brillo del shader ajustado a ojo con capturas; de día la luz va a × 0,45, según `Headlights.Night`; en el aire se apagan con τ 0,1 s; el calor, al 25 % del de las toberas.
- Rivales a más de 25 m, la llama a 30 Hz; a más de 60 m, a 15 Hz. La luz y el calor entran y salen en 0,4 s, así que durante el cambio puede haber 4 rivales con luz.
- **Coste** (parrilla parada, 1600 × 900, ABBA, medido con las llamas largas): los thrusters, de 0,09 a 0,17 ms. Etapas 2 y 3 juntas: `n2`, +0,31 ms en persecución y +0,25 en cabina; `d2`, +0,41 en persecución; con toda la parrilla delante, +0,38 y +0,42. Ningún frame de más de 16,7 ms. Queda sitio para el vapor dentro de los +0,8.
- **Trampas**: la altura hasta la pista tiene que contar lo que baja la nave al aterrizar y en los pianos (`WriteFlames`). En las sondas, `paused` es un nombre reservado de `SceneTree`; la sintaxis se comprueba con `--headless --check-only --script`.
- Sin confirmar: parón de 1,4 s en la parrilla, antes del GO, en las dos sondas que arrancaban sin caché de shaders; con caché, 140 ms como mucho.
- Sin comprobar con sonda: saltos, cuestas, peraltes, túnel, TIME TRIAL, la boca que falla con daño y PARTICLES en LOW.

## Idle de las naves: etapa 4, vapor (0.49.2)

(spec `docs/naves-7-idle.md`, el vapor, rama `feature/ship-idle`): hecha y validada por el usuario jugando.

- `VaporField` (reglas puras: 1.200 bocanadas en arrays fijos, emisión, caída, golpe contra la pista, tinte y tope) y `VaporView` (nodo «Vapor», hijo de `Main`: un solo `MultiMesh` para todas las naves, siempre puesto). Las cantidades de cada nave van en su `IdleProfile` (`VaporRate`, `PuffRate`, `PuffSpeed`); la opacidad, en `IdleVapor` del Inspector de `Player`, grupo «Idle» (0 lo apaga).
- **Concreta la spec**: los rivales sueltan siempre la mitad (acuerdo de la etapa 0), a más de 60 m la mitad de eso y a más de 150 m nada. Con el tope lleno, la bocanada nueva sustituye a la más gastada de la nave más lejana que la suya; la tuya siempre emite. Cerca de la cámara se borra: nada hasta 2 m, entera a 3 m.
- Cada bocanada guarda su plano de pista y lo refresca al avanzar 1 m (error máximo en tests, 7,4 cm en TEST HILLS a 18 m/s; 0 en circuit_01). Se funde con el suelo por la altura sobre ese plano, sin leer la profundidad.
- La luz se calcula de la ambientación. HAMMER de día parecía una mancha blanca plana: se bajó la luz de día (`DayLight` 0,48, `DayLightSun` 0,38) y se dio volumen en el shader.
- **Coste** (parrilla parada, 1600 × 900, ABBA): el vapor, de 0,15 a 0,31 ms. Todo el idle en `d2`, de 0,63 a 0,68 en persecución y de 0,69 a 0,74 con toda la parrilla delante, bajo el límite de 0,8. En `n2`, medido solo antes de la última mejora: de 0,44 a 0,70, de 0,67 a 0,81 y, en cabina, de 0,12 a 0,14. Ningún frame de más de 16,7 ms. La parrilla mezclada gasta 865 bocanadas de media.
- **Trampa**: en Debug cada operación de `Vector3` es una llamada; pasar el bucle a escalares bajó el cálculo de 0,18 a 0,09 ms.
- Límites conocidos: se dibuja encima de las llamas, el calor y el humo de daños; las sondas de reflejo no lo ven; el de los rivales cambia de luz de túnel con tu nave, no con la suya.
- Sin comprobar con sonda: cuestas y peraltes (solo tests), túnel, TIME TRIAL, vapor con daño, PARTICLES en LOW y las demás ambientaciones.

## Idle de las naves: etapa 5, sonido (cierre, 0.49.3)

(spec `docs/naves-7-idle.md` 6, rama `feature/ship-idle`): hecha y validada por el usuario de oído. Cierra la spec.

- `HoverHum`, `LiftJet` y `VaporPuff` (puras), juntas por nave en `IdleVoices`; `IdleSoundFrame` les pasa lo del idle en cada frame. Los datos de cada nave, en `IdleProfile.Sound`. En la tuya entran con lo de fuera (cabina y túnel); en los rivales, antes de su filtro de distancia.
- El motor parado: `EngineSynth.IdleAmount`. Con el idle a 0, tu motor y el de los rivales salen iguales muestra a muestra que antes (comparado por hash con el commit anterior).
- **Concreta o aparta de la spec**: los volúmenes se llaman `SynthIdleHum`, `SynthIdleJet`, `SynthIdleVapor`, `SynthIdleCore` y `SynthRivalHover` (Inspector, «Sintetizador» > «Idle» y «Rivales»), porque `IdleVapor` ya era la opacidad del vapor; los soplos sueltos de VECTOR también dan tirón, flojo; el siseo de fondo de los rivales, solo en los 3 cercanos. La firma sigue sonando en parado (validado por el usuario).
- **Coste** (parrilla parada, 1600 × 900): el sonido, de 0,2 a 0,5 ms por frame. **Todo el idle, de 1,0 a 1,5 ms, por encima del límite de 0,8**; se le dijo al usuario y se deja así. Casi todo es mover los cascos (de 0,85 a 0,97 ms); llamas, luz y calor apenas se notan. Ningún frame de más de 16,7 ms en estas medidas. Si hay que bajarlo: mover los cascos rivales a la mitad de frecuencia.
- **Corrige las etapas 3 y 4**: sus totales eran optimistas. El mismo script y el mismo código de la etapa 4 dieron 0,13 ms un rato y 0,64 después (`n2`, cabina). El total cambia mucho de una partida a otra: no fiarse de una sola.
- **Trampas**: en Debug, filtrar y sortear ruido muestra a muestra cuesta mucho; `Biquad.Process` y `SynthRandom.Fill` por bloques, con lo demás, lo bajaron de 14,6 a 8,6 ms por segundo de audio y nave (con soplos seguidos). Para medir el sonido, bloques de 1 s: el zumbido tarda en apagarse. `AudioEffectRecord` puesto en marcha no graba tu motor: mirar los picos de los buses.
- Los avisos «Engine buffer underrun» al cargar, en la pausa y con F10 ya salían en la etapa 4.
- Sin comprobar con sonda: túnel, TIME TRIAL y el sonido con daño.

## Movimiento en pista: etapas 0 y 1, inventario e inclinación (0.50.0)

(spec `docs/naves-8-movimiento.md` 1, 2, 3.1 a 3.4, 3.6, 3.9 y 5.3, rama `feature/ship-ride-motion`): hechas y validadas por el usuario jugando. Solo en tu nave; los rivales, en la etapa 4.

- `RideProfile` (ficha), `RideMotion` (inclinación, morro, deriva, latigazo y derrape; `RidePose`, `RideInput`, `RideSettings`), `Spring`, `HullClearance` (altura mínima) y `HullExtremes` (puntos extremos: los escribe `tools/make_hull_extremes.py`, y una prueba los compara con los `.glb`). Ajustes en el Inspector de `Player`, grupo «Ride».
- **Se aparta de la spec (acordado en la etapa 0)**:
  - Se calcula en el paso de física y se escribe en `_ship`, que ya se mueve ahí. En cada frame no cabía en los +0,1 ms; a más de 60 Hz se ve igual que la nave y las cámaras, que también van a 60.
  - El muelle de altura de 3.8 se adelanta a esta etapa, solo para el saltito del latigazo.
  - Los focos, las manchas y la luz en pista cuelgan del cuerpo (`Spaceship.LightMount`) y el haz visible, de la nave. Con `RideAmount` a 0 los faros no quedan como antes: ya no se inclinan.
- **Concreta la spec**: pasos del muelle de 1/240 s (con 1/120, hasta 0,67° entre 60 y 240 fps); un latigazo por cambio de orden; `RideRebound` no toca el muelle del morro, como en la maqueta; una nave sin puntos extremos usa las esquinas de su caja.
- **Acordado para la etapa 2**: en el aire, `as` = −14, la gravedad del juego (la spec dice −6, la de la maqueta); el cabeceo directo de 3.8, suavizado unos 0,07 s (en TEST HILLS a tope saltaba hasta 1,1° por paso); la aceleración, de la velocidad del motor antes de los choques. Vigilar los chorros del retro en cabina.
- **Medido** (carrera, 8 naves, 1600 × 900, una toma por vista, antes de escribir el código): mover los 8 cascos en cada frame, +1,8 ms en persecución y +1,1 en cabina; en cada paso de física, de +0,25 a +0,46 y +1,0, esta con mucho ruido. El coste real de esta etapa está sin medir (etapa 4).
- **Trampa**: `ShipPhysics.Surface.Height` es vertical y lleva la Y de antes del paso: en cuesta engaña hasta unos 18 cm. Para la altura sobre la pista, `(GlobalPosition.Y − Surface.SurfaceY) × Normal.Y`.
- Trampas de las sondas: la tecla C solo llega con `InputEventKey`; tras F10, Godot renombra `WorldLights` (`@Node3D@…`), así que no hay que buscarlo por nombre.
- Límite conocido: con F10 en plena curva la nave se endereza un instante (solo depuración).
- Sin comprobar con sonda: BLADE y HAMMER en marcha, cuestas y peraltes, túnel y TIME TRIAL. `WallAirTests.Mix_DoesNotAllocate` falló en una pasada completa y suelto pasa, como el de los postes.

## Movimiento en pista: etapa 2, peso (0.50.1)

(spec `docs/naves-8-movimiento.md` 3.5, 3.7, 3.8, 3.9 y 5.2, rama `feature/ship-ride-motion`): hecha y validada por el usuario jugando. Solo en tu nave.

- `RideMotion` suma cabeceo y avance con gas y freno, tirón y temblor del boost, vida a tope, suspensión y aterrizaje. `ShipPhysics.MotorAcceleration` da la aceleración del motor sin los golpes, y `ShipBoost.ImpulseStarts`, los arranques. En el Inspector, `RidePitch`, `RideBoost`, `RideLife` y `RideSuspension`.
- `LandingCompression` ya no mueve el casco: queda para la cabina (hasta la etapa 3) y para `RideAmount` a 0.
- **Se aparta de la spec o la concreta**: lo acordado en la etapa 0 (−14 en el aire, cabeceo de la suspensión suavizado 0,07 s, aceleración antes de los golpes), y además:
  - La altura mínima no puede ir más de 8 cm por detrás al subir: solo con el suavizado de 3.9, un golpe fuerte dejaba una punta de HAMMER a 0,19 m. Ahora, 0,37 m como poco.
  - En cabina, los chorros del retro no siguen al casco (`Spaceship.SetThrusterOffset`), para que no bailen delante de la vista.
  - Lo del fantasma (5.2) se adelanta a esta etapa, para no guardar el temblor en los récords: `Player.ShipRotation` usa `RideMotion.SteadyRoll`, sin nada de más de 10 Hz.
  - Junto al muro también se apaga el vaivén lateral de la vida a tope.
- **Medido en el juego** (VECTOR): morro +4,9° al salir y −7° al frenar; el boost baja 0,16 m y avanza 0,84; en TEST HILLS, el aterrizaje fuerte hunde 0,68 m y mete el morro 8,5°, a 1,7° por paso como mucho.
- **Trampa de los tests**: los márgenes de la sección 8 se midieron en la maqueta, con la vida a tope puesta. Sin ella, la frenada de BLADE se queda en 4,9° y no llega a los 5°.
- Para una sonda en otro circuito: instancia `Main.tscn` y pon `Track.Definition` antes de añadirla al árbol. Vale mientras el menú no haya elegido circuito.
- Sin comprobar con sonda: el boost cancelado con S (solo tests) y BLADE y HAMMER en marcha. El coste, en la etapa 4. `CollisionTimingTests` puede fallar si corre otra tanda a la vez; suelto pasa.

## Movimiento en pista: etapa 3, cámaras (0.50.2)

(spec `docs/naves-8-movimiento.md` 4, rama `feature/ship-ride-motion`): hecha y validada por el usuario jugando.

- `ChaseCameraLife` (persecución) y `CockpitRide` (cabina), puros. `RideMotion` les da `Acceleration` y `Drift`. Ajustes `Chase*` en el Inspector de `Player`, grupo «Ride»; `ChaseLife` a 0 es la cámara de antes. Todo va también × `RideAmount`.
- **Concreta la spec**:
  - En derrape se apaga también el FOV extra del boost (la tabla de 4.1 no lo dice, la prueba 12 sí), y va × SPEED FOV, como el de siempre.
  - Junto a la barrera se recorta la apertura y, si no basta, lo que se retrasa. Queda a 1,2 m de ella. Solo se quita lo nuevo: donde la cámara de siempre ya estaba, ahí se queda.
  - Con COCKPIT SHAKE a 0, la vista ya no baja al aterrizar (antes, siempre).
  - Los chorros del retro van ahora con la cabina, que se mueve con el 35 % del casco.
- `LandingCompression` se queda solo para `RideAmount` a 0.
- **Medido en el juego** (VECTOR): en cabina, cabeceo de ±3° y tirón de 12 cm como mucho; en el salto de TEST HILLS, la cámara cambia hasta 13 cm por paso respecto a la nave, al aterrizar.
- **Trampa**: con peralte, `SurfacePoint.Lateral` es el del punto en vertical bajo la posición, no el de su sección. A 4 m de altura y 25° engaña 1,8 m: para algo alto, `Dot(posición − Frame.Position, Frame.Right)`.
- Trampa de las sondas: al chocar, la nave gira de golpe y la cámara, medida en sus ejes, salta varios metros. Pasa igual con `ChaseLife` a 0: no es la cámara. El piloto tarda unos 19 s en llegar al salto de TEST HILLS.
- Sin comprobar con sonda: el túnel, y BLADE y HAMMER.

## Movimiento en pista: etapa 4, rivales y cierre (0.50.3)

(spec `docs/naves-8-movimiento.md` 5.1 a 5.3 y 7, rama `feature/ship-ride-motion`): hecha y validada por el usuario jugando. **Spec cerrada.** Los valores definitivos son los de la spec.

- `RivalShip` lleva su `RideMotion`, con la ficha de su nave y los ajustes del `Player`. `RideInput.From` saca los datos de `ShipPhysics` para tu nave y para los rivales. Sus luces en pista y sus faros cuelgan de su `LightMount`, así que no se inclinan ni con `RideAmount` a 0.
- El casco y el cuerpo se escriben de una vez (`Transform`), no con posición y rotación por separado: cada escritura recorre todo lo que cuelga.
- El piloto de los rivales corrige a izquierda y derecha más de 100 veces en 75 s, pero no da latigazos falsos: en los tests, 0 en las tres naves.
- El cono de vapor (tu nave y rivales) descuenta lo que sube o baja el casco al recortarse contra el suelo.
- **Medido** (carrera, 8 naves, 1600 × 900, sin vsync, `RideAmount` a 1 menos a 0 por bloques alternos, dos tomas): persecución +0,09 y −0,07 ms; cabina −0,09 y +0,10 ms. Es ruido (error de ±0,07 a ±0,13): cumple el objetivo de +0,1 ms. Con `RideAmount` a 0 se siguen haciendo las cuentas y escribiendo los cascos, así que esa parte no sale en la resta. Los frames lentos caen en los mismos momentos con y sin movimiento, salvo un pico suelto de 39 ms en cabina, sin repetir y sin causa conocida. El cono se cambió después de medir.
- **Trampa de los tests**: un `RivalRaceContext` sin `Respawn` recoloca al rival sin parar y parece que casi no gira.
- Límite conocido: la punta que usa la inclinación de los rivales no cuenta el rebufo (menos de 1°).

## Colisión al casco: etapas 0 y 1, inventario y muro (0.51.0)

(spec `docs/naves-9-colision.md` v1.0, rama `feature/hull-collision`): hecha y validada por el usuario jugando. Contra el muro choca el contorno del casco con el rumbo de cada momento. Quedan el choque de frente y la recolocación (etapa 2), entre naves (3) y el cierre (4).

- **Se aparta de la spec**: el roce con el muro también tiene la tolerancia de 0,1 s que 6.4 da entre naves (`BarrierContactTolerance`). Al girar cambia lo que sobresale el casco y el contacto parpadea: sin ella cobraba el 4 % de entrada hasta 25 veces en 1,5 s y BLADE bajaba a 149 km/h donde antes iba a 286. Solo con contorno: con `HULL` apagado, todo como antes.
- `BarrierTouch.IsStart` marca el primer paso de un contacto. Para contar roces se usa ese, no el paso de `Contact` de falso a verdadero, que parpadea (`HIT` de F9 y `StintRunner`).
- Si el contacto empieza de cola y, sin soltar el muro, se gira el morro hacia él, no se cobra el 4 %, solo la fricción.
- `AxisDistance` es ahora la del punto del casco que toca (chispas y destello). `BarrierContactAhead` solo cuenta con `HULL` apagado. El sonido del golpe no usa el punto: nunca ha llevado posición.
- Una nave hecha con `with` a partir de otra no hereda su contorno si cambia de tamaño: usa su rectángulo.
- Contornos: los de la tabla de la spec, a 1,6 cm como mucho del casco (BLADE). `tools/make_hull_shapes.py` saca casi los mismos.
- **Inventario**: la barrera devuelve la nave dentro en el mismo paso (probado hasta 3 m fuera; a tope con boost se avanzan ~2,4 m por paso). Entre naves, 14 de 36 cobros del 4 % llegaban a menos de 0,1 s del contacto anterior. A la lista de 5.2 le faltan el vapor, las luces de la nave atravesable, estelas y toberas, el piloto de los rivales y el simulador.
- **Medidas de partida para las etapas siguientes** (8 carreras de `circuit_01` simuladas con las clases reales, sin Godot; la octava nave, con un piloto rival): entre naves, 7 golpes medios y 1 fuerte; contra el muro, 21 y 3; nadie atascado. Tras la etapa 1: 8 y 0; 19 y 3; nadie atascado. `BalanceRunner`, idéntico. En él, VECTOR gana S4 por 0,050 s a HAMMER, no por los 0,033 de antes.
- **Coste** (8 naves, por paso): +0,002 ms en pista y +0,03 ms con las 8 contra el muro, sin basura.
- Límite conocido: la inclinación del casco no cuenta, así que muy inclinado el dibujo se separa un poco del contorno.
- **Trampa de las pruebas**: con `APPDATA` en una carpeta vacía el juego compila otra vez los shaders y va a tirones; para medir, copiar antes `shader_cache` y `vulkan`.

## Colisión al casco: etapa 2, de frente y sin recolocación (0.51.1)

(spec `docs/naves-9-colision.md` 4 y 5, rama `feature/hull-collision`): hecha y validada por el usuario jugando. De frente, la nave se queda en el muro; con gas sale sola. Ya no hay recolocación. Quedan entre naves (etapa 3) y el cierre (4).

- El golpe de frente y la salida (`WallExit`) actúan también con `HULL` apagado: ese interruptor solo cambia la forma. La salida y el tope del motor usan el contacto con su tolerancia de 0,1 s.
- **Se aparta de la spec**:
  - Al librarse del muro, BLADE sale a 69 km/h y HAMMER a 64 (VECTOR, 54); la spec pide 60. Los valores no se tocan y la prueba 11 admite 70. El usuario lo sabía al validar.
  - De frente, el roce tampoco endereza el morro (`GrazeStraighten` × 1 − `Front`), también en un primer toque lento. Sin esto, tras el golpe la nave rebotaba unos centímetros, volvía a tocar y el morro saltaba unos 23° ya casi parada. Por eso la salida tarda algo más: 1,15 s VECTOR, 1,47 BLADE, 1,25 HAMMER.
- **Añadido, pedido por el usuario: rodear a una nave parada** (`ClearLine.Around.cs`). Un rival detrás de una parada la seguía a 0, y parado no puede girar; con varios juntos nadie arrancaba, y dos de los tres casos los tapaba la recolocación. Ahora, tras 1 s a menos de 18 km/h detrás de otra igual de lenta, va despacio (14 a 36 km/h) por el carril con más sitio, sin errores de conducción mientras tanto. Con el límite en 3 m/s, dos rivales empujándose a paso de tortuga se quedaban fuera de la regla.
- Girando contra el muro a más de 35°, el tope del motor frena mucho la nave (antes seguía a unos 286 km/h): es lo que dice 4.2.
- `RSP` de F9 es ahora `STK`. En el simulador, una tanda con más de 3 s seguidos de atasco no vale.
- Los `Reset` de sonido y efectos que usa también la colocación en la salida se quedan. `RivalEngineSynth.ResetDrive` solo lo usan ya las pruebas.
- **Medido** (simulado, `circuit_01`): 8 carreras normales, entre naves 8 golpes medios y 0 fuertes, contra el muro 19 y 3, nadie atascado y la regla de rodear no actúa. 24 carreras con una nave parada: acaban los 7 rivales en todas (antes, en 3 de 8 no acababa ninguno). `BalanceRunner`, idéntico. En el juego, con tu nave parada en la parrilla, los 7 pasan sin atascos.
- **Límites conocidos**: en una de esas 24, un rival fue 5,75 s pegado a la parada, empujándola a unos 7 km/h (la spec pide 3 s), y salió solo. En la parrilla, un rival apartó unos 10 m a la nave parada. Rendimiento sin medir.

## Colisión al casco: etapa 3, entre naves (0.51.2)

(spec `docs/naves-9-colision.md` 6 y 7, rama `feature/hull-collision`): hecha y validada por el usuario jugando. Las naves chocan entre sí con las piezas de sus cascos, y si una punta queda trabada en otra nave, se sueltan. Queda el cierre (etapa 4).

- **Se aparta de la spec o la concreta**:
  - Separación: de las 6 vueltas, las 3 primeras van cada una por su eje y las demás todas por el mismo (`Clearance`). Con dos cascos encajados, una pieza empujaba a un lado y otra al contrario, y no acababa nunca.
  - El tiempo del desenganche tiene tope (`UnhookDelay` + `UnhookBlend`): si no, tras un rato largo trabadas seguiría empujando después de soltarse.
  - Con más de 1,5 m de diferencia de altura, la tolerancia y el desenganche se cortan al momento.
  - Con una nave contra el muro, la otra resbala lo de las dos: hasta 8 m/s.
- Durante la tolerancia de 0,1 s, `Touched` sigue siendo verdadero: si no, cada hueco ponía a cero el atasco (`STK`).
- `IContactShip.ContactHull` a null (`HULL` apagado) en cualquiera de las dos: los rectángulos de siempre.
- **Aviso de 6.1**: de frente, dos naves a tope con boost pedirían unos 14 subpasos (el morro de HAMMER mide 0,70 m) y el tope es 8. Contra una parada bastan. En las pruebas no se ha escapado ningún choque, tampoco de frente.
- **Medido** (simulado): 64 carreras de `circuit_01`, entre naves 42 golpes medios y 13 fuertes (con los rectángulos, 63 y 15); contra el muro 187 y 34 (180 y 29); nadie atascado y acaban todas. 24 con una nave parada: acaban los 7 rivales en todas, atasco máximo 1,48 s. Trabadas en paralelo: 0,9 s como mucho (sin la regla, unos 4 s). Empujando de lado con más ángulo aún pueden seguir juntas más rato. `BalanceRunner`, idéntico.
- **Coste** (8 naves, por paso, sin Godot): sueltas, como antes; amontonadas a la fuerza, **+0,14 ms**, más que el objetivo de +0,1. En la parrilla (filas a 16 m) no se tocan. Sin basura. En el juego, `HULL` encendido no salió peor que apagado, en una medida corta, con ruido y casi sin contactos.
- **Trampa de las pruebas**: para provocar un contacto en el juego, dejar la nave parada en la parrilla: el de detrás la empuja. Acelerando se va delante de todos, y persiguiendo a un rival sin seguir la pista acaba en el muro.

## Colisión al casco: etapa 4, cierre (0.51.3)

(spec `docs/naves-9-colision.md` 9 y 12, rama `feature/hull-collision`): **spec cerrada** por el usuario. Sin cambios de código: solo comprobaciones, documentos y versión.

- **Valores definitivos**: los de la spec, que ya son los valores por defecto del código; ninguna escena los pisa. El simulador usa esos valores por defecto, no el Inspector: un cambio hecho solo en el Inspector no lo ve.
- `barreras-y-colisiones` 7 y `rivales-3-contacto` 5.2 y 5.3 llevan la nota de que los sustituye esta spec.
- **Medido en el juego** (8 naves desde la salida, sin vsync, `HULL` alternando cada 30 pasos, dos tomas): la mediana del paso de física entero cambia menos de 0,01 ms (0,70 en la primera toma y 0,65 en la segunda, en la salida). En la segunda, ningún frame pasa de 19 ms. En la primera hubo uno de 126 ms en la salida, sin repetir; lo más probable es que fuera la sonda al activar el piloto, sin demostrar. Un paso de 8 ms hacia el primer contacto salió con `HULL` apagado: no es del casco.
- Queda por encima del objetivo, solo simulado: +0,14 ms por paso con las 8 amontonadas a la fuerza.
- No consta hecha la prueba manual 13 (TIME TRIAL con fantasma y un choque de frente).
- **Trampa de las medidas**: al alternar un interruptor, no empezar siempre por el mismo estado ni activar nada en el primer bloque: los picos del arranque se le apuntan a él.

## Choques espectaculares: etapas 0 y 1, inventario, giro y peso (0.52.0)

(spec `docs/naves-12-choques.md` v1.0, rama `feature/crash-reactions`): hecha y validada por el usuario jugando. Los golpes giran la nave según dónde le dan y el casco acusa el peso; los fuertes solo cruzan. Quedan el trompo (etapa 2), el espectáculo (3) y el siniestro, el sonido y el cierre (4).

- **Adelantado a esta etapa, con el sí del usuario**: la recuperación de los pilotos (11, `SpinRecovery`). Un fuerte ya puede girar la nave más de 90° y el piloto de antes no salía de ahí.
- **Se aparta de la spec o la concreta**:
  - El muro tiene sus propios rebotes y pérdidas: antes los compartía con los golpes entre naves, que no cambian.
  - Con `gk` < 1, el motor va a la velocidad real hacia el morro y `gk` solo baja el agarre lateral (`ShipDynamics.StepLoose`). Al girar con el timón, el motor conserva su velocidad solo en proporción a `gk`.
  - Varios golpes en un mismo paso se suman y se aplican una vez, al empezar el siguiente.
  - De frente (4.2 dice que no cambia): el agarre se pierde solo en la proporción 1 − `front`, y durante los 2 s de la salida el roce endereza de una vez en la proporción `front`. Repartido en 0,1 s, la nave se despegaba del muro y BLADE tardaba 2,08 s en salir en vez de 1,47. Ahora es idéntico a `naves-9`.
  - `ClearLine` esquiva a la que va hacia atrás y a la parada que viene de un golpe (`SpinState.Stray`). A la que se para sin más, la sigue como antes.
  - Con `HULL` apagado, el muro no gira la nave: no se sabe dónde toca.
  - La cabina y su cámara aún no siguen el peso del golpe (`RideMotion.CabinPose`): es de las cámaras.
- **Aceptado por el usuario**: en un medio, VECTOR gira **hacia** el muro (toca primero con el ala trasera); a 12° y sin corregir baja de 288 a 58 km/h en 1 s. Con contravolante, sale como antes. Un medio sin corregir cruza de 36 a 39° (la spec habla de 15 a 30) y un fuerte de lado con gas pierde en 1 s un 45 % en VECTOR y BLADE y un 24 % en HAMMER.
- `CRASH` en F9: apagado, física y órdenes idénticas a `naves-9`, bit a bit. Encendido, idénticas hasta el primer contacto.
- **Medido** (64 carreras simuladas de `circuit_01`, antes → ahora): entre naves, 42 → 68 medios y 13 → 21 fuertes; contra el muro, 187 → 193 y 34 → 34; acaban todos y nadie se atasca. Golpe más fuerte, 172 km/h: siniestros habría 0. Último, de media, 130,8 → 131,3 s. `BalanceRunner`, idéntico. Rival girado a 180 o 90°, o contra el muro: hacia delante en 2,9 s como mucho.
- **En el juego** (8 naves, 31 s, sin vsync): peor frame 26 ms, ninguno lento junto a un golpe, pero hubo solo 4. Sin comparar con la versión anterior.
- **Sin probar por el agente**: fantasma con un golpe, cabina y sonido.
- **Trampas de las pruebas**: una sonda que recorre la escena en cada paso da un tirón de 35 a 50 ms cada 2 s (la basura de `GetChildren`). Los tests de tiempos de audio fallan si a la vez corren simulaciones. Desde GDScript no se leen el giro ni la pose: hace falta una sonda en C#.

## Choques espectaculares: etapa 2, el trompo (0.52.1)

(spec `docs/naves-12-choques.md` v1.0, rama `feature/crash-reactions`): hecha y validada por el usuario jugando. Un golpe fuerte que deja la nave girando deprisa acaba en trompo, los pilotos lo sueltan todo y las cámaras lo siguen. Quedan el espectáculo (3) y el siniestro, el sonido y el cierre (4).

- **Se aparta de la spec o la concreta**:
  - En cabina, la cabeza se adelanta al giro, como dice la spec; la maqueta la retrasa.
  - El peso del casco en cabina (45 % y 30 %) mueve solo la cámara del mundo, no la de la cabina 3D. El giro de la cabeza, las dos.
  - En trompo, la cámara de persecución usa la velocidad real: la del motor sube y baja con cada vuelta del morro. Se queda a 1,2 m de la barrera y 0,45 m sobre la pista como mínimo.
  - F3 (depuración) solo hace girar la nave, sin empujón ni daño, una vez a cada lado.
  - `YOUR SPN` va encima de las filas de los rivales en F9, porque debajo no cabe en pantalla. En TIME TRIAL no sale.
- **Pruebas de `naves-9` ajustadas**: suponían que un fuerte nunca acaba en trompo. En `WallExitTests`, el tiempo en trompo no cuenta como clavada (A o D lo alargan, y la spec lo permite). En `RivalWallExitTests`, el rival tiene que ir hacia delante medio segundo seguido antes de 8 s, en vez de mirar solo el instante 8.
- `CRASH` apagado sigue siendo idéntico a `naves-9`, y encendido, a la etapa 1 hasta el primer trompo, bit a bit.
- **Medido** (64 carreras simuladas de `circuit_01`, etapa 1 → 2): 126 trompos, unos 2 por carrera (34 carreras sin ninguno, 9 en la que más). Entre naves, 68 → 99 medios y 21 → 56 fuertes; contra el muro, 193 → 239 y 34 → 41. Acaban todos; atasco más largo, 0,68 s. Último, de media, 131,3 → 134,1 s. `BalanceRunner`, idéntico.
- **Pendiente para la etapa 4**: 11 golpes de 180 km/h o más y poco de frente (10 entre naves y 1 contra el muro; el mayor, 282) serían siniestros: 1 cada 6 carreras, y el objetivo es 1 cada 10 como mucho. Vienen de choques en cadena: la que se da la vuelta cruza la pista y las de detrás se la encuentran de lado. Hacer que `ClearLine` previera su movimiento no lo mejoró (68 fuertes, 16 de 180 o más) y se quitó.
- **En el juego**: F3 a 288 km/h, 1,2 s y 256°; un fuerte contra el muro, 0,93 s y 172°. Los siete rivales puestos en trompo van hacia delante en 3,5 s como mucho. 27 s de carrera con 8 naves, sin vsync: peor frame 26 ms, ninguno lento junto a un golpe.
- **Sin probar por el agente**: la cámara de trompo en el túnel y en peralte, el fantasma con un trompo y el sonido.

## Choques espectaculares: etapa 3, el espectáculo (0.52.2)

(spec `docs/naves-12-choques.md` v1.0, rama `feature/crash-reactions`): hecha y validada por el usuario jugando, con los valores de la spec (`CrashCameraKick` y `CrashLight` a 1). Golpe de cámara con dirección, luz del golpe, marcas del trompo y 420 chispas por segundo al raspar en trompo. Queda la etapa 4: el siniestro, su daño, el sonido y el cierre.

- **Se aparta de la spec o la concreta**:
  - Los muelles del golpe de cámara usan la solución exacta (`Spring.Swing`) en vez de subpasos: da lo mismo a cualquier fps. Varios golpes en un paso se suman, sin pasar de uno fuerte. El tope de la barrera y de la pista cuenta también el golpe.
  - Luz: 4 en total, porque en 64 carreras nunca hay más encendidas a la vez. Energía 13 (`CrashLightPool`); la maqueta equivale a 15,3. Se queda en el punto del golpe. Entre naves se separa 1,7 m hacia arriba: de lado quedaría dentro de un casco.
  - Contra el muro la luz suma poco: la barrera ya tiene su destello, y la spec la baja al 45 %.
  - Tras un fuerte contra el muro, la luz del roce tarda unos 0,35 s en entrar: es la regla que ya tenía `BarrierFlash`.
  - Marcas con clase propia: `DriftMarkTrail` mide lo que avanza el centro, y un trompo sobre sí mismo no dejaría marca. Al medio segundo queda un tercio del rojo vivo, como en la maqueta.
  - Con `HULL` apagado, un golpe contra el muro usa la sacudida de antes: no se sabe hacia dónde empuja. Con `CRASH` apagado, vuelven la sacudida, la luz de la barrera y las chispas de `naves-9`.
  - F3 da el golpe de cámara y las marcas, pero no la luz.
- **Medido**: 64 carreras y `BalanceRunner`, idénticos a la etapa 2. En el juego, la cámara se mueve 0,77 m en un fuerte y 0,31 en un medio (en cabina, la décima parte) y no pasa de 1,2 m de la barrera. Unos 29 s de carrera con 8 naves, 20 golpes y 17 trompos, sin vsync: peor frame 27 ms y ninguno lento junto a un golpe. Quitar las marcas no baja el tiempo por frame.
- La luz, mirada en las 5 ambientaciones contra el muro y entre naves: no quema la barrera.
- **Sin probar por el agente**: las marcas en el piano y en peralte, los golpes dentro del túnel y el raspado en trompo visto en el juego.
- **Trampa de las medidas**: el tiempo por frame cambia mucho entre dos ejecuciones iguales (mediana de 4 a 10 ms). Para saber si algo cuesta, alternarlo encendido y apagado en la misma tanda.

## Choques espectaculares: etapa 4 y cierre, el siniestro (0.52.3)

(spec `docs/naves-12-choques.md` v1.0, rama `feature/crash-reactions`): hecha y validada por el usuario jugando. Un golpe muy fuerte lanza la nave: salto, vuelta de campana, dos caídas de panza, 6 puntos de daño, y su cámara, efectos y sonido. Con esto queda **cerrada la spec**. Valores finales: los de la spec, salvo el umbral.

- **Umbral del siniestro: 220 km/h, decisión del usuario** (la spec dice 180). En 64 carreras: con 180, 12 siniestros (1 cada 5); con 200 o 210, 7; con 220, 5 (1 cada 13); con 240, 4. El objetivo es 1 cada 10 como mucho. Entre 180 y 220 hay trompo, con el tope de giro de 180. `WreckSpeed`, en el grupo «Choques».
- **Se aparta de la spec o la concreta**:
  - La vuelta de campana se reparte según lo que quede de vuelo, así acaba derecha aunque la pista suba, baje o se incline. Durante el siniestro la nave no despega ni aterriza por su cuenta: cada caída se avisa con `ShipVertical.Crashed`, no con `Landed`.
  - Boca abajo y de costado, la altura mínima del casco usa una segunda lista de puntos por nave (`RolledExtremes`, de `tools/make_hull_extremes.py`). Con la de siempre, HAMMER bajaba a 0,18 m.
  - El golpe × 0,86 es el fuerte de siempre reproducido más lento (`LandingVoice` admite velocidad); no se genera otro sonido.
  - Varios golpes en un mismo paso: solo uno empieza el siniestro. Durante uno, otro golpe gira la nave pero no lanza otro. Entre el muro y una nave en el mismo paso, el daño es el de los dos.
  - Alargándolo con A o D, un siniestro puede pasar de 4 s. Sin tocar nada, menos.
  - Máximo de bocanadas de humo: de 120 a 260, reservado al montar la carrera, como las chispas.
  - Mayúsculas + F3 fuerza el siniestro sin las chispas, el destello, el sonido ni el daño del golpe: no hay choque.
- **Se deja así**: al rozar el muro en pleno vuelo, las chispas salen a la altura de la pista. Un siniestro a menos de 0,6 s de otro fuerte puede quedarse sin su golpe (límite de `sonido-8`). Tras F10 justo después de una caída, las chispas de la panza siguen hasta 0,45 s.
- **Medido con 220** (64 carreras de `circuit_01`): 5 siniestros con 10 naves, 123 trompos (unos 2 por carrera), entre naves 98 medios y 57 fuertes, contra el muro 242 y 42. Acaban todos; atasco más largo, 0,68 s. Último, de media, 134,4 s (130,8 antes de la spec). `BalanceRunner`, idéntico al de antes de la spec: VECTOR sigue ganando S4 por lo mismo.
- **En el juego** (con 180): sube 3,1 m, 360° justos, dos caídas, 6 puntos contra el muro; cabina → fuera → cabina a los 0,7 s; F4 no pierde la cámara; la pausa lo congela; F10 y `PlaceAt` dejan la nave limpia; en el túnel y con 25° de peralte la cámara no atraviesa nada. Una carrera con 8 siniestros, sin vsync: peor frame 12 ms.
- **Fantasma**: cabe sin cambiar el formato ni la firma; a 20 Hz la vuelta se interpola por el lado bueno (comprobado con una prueba, no en el juego).
- **Para `naves-10`**: `RideMotion.AddImpulse(altura, cabeceo, inclinación)` ya existe; esa spec aún no está en el repo.
- **Trampa de las pruebas**: con la sonda abierta, una tecla pulsada fuera de ella llega a su ventana. Anotar las teclas recibidas antes de dar un fallo por bueno.

## Destrucción de la nave: etapa 1, daño 3 nuevo (0.53.0)

(spec `docs/naves-13-destruccion.md` v1.1, rama `feature/ship-destruction`): hecha y validada por el usuario jugando. Llamas, humo, brasas, chispazos, luz, calor y sonido del fuego en nivel 3, en las tres naves y en los rivales. Quita el fuego y el humo de nivel 3 de `efectos-4`; el nivel 2 no cambia. Quedan los cascos rotos, la destrucción y el cierre.

- **Decisiones del usuario, contra la spec (3.1 y 3.2)**:
  - **Llamas**: la mitad de largas que en la spec. Al correr se tumban contra la marcha hasta unos 80° (la spec las paraba en 35°) y pierden un 25 % de largo y un 30 % de ancho. Tumbadas y vistas desde detrás no se verían: el shader les deja algo de grosor.
  - **HAMMER**: una sola llama en la chimenea (`SingleFlame`); la segunda flotaba al lado.
  - **Humo de tu nave desde fuera**: casi se quita donde tapa la pista; entero junto al fuego y por encima del horizonte. Se abre con la velocidad (del todo a 40 m/s). `SevereSmokeClear`, grupo «Destrucción». El de los rivales sigue tapando.
  - **Fuera el cono de vapor** de `efectos-9`, en todas las naves, con su código. SPEED LINES queda solo para las líneas del rebufo.
- **Se aparta de la spec o la concreta**:
  - Las llamas nacen en la piel del casco (`SkinGaps`), no a 12 cm fijos. Las tuyas no se dibujan en cabina; humo, brasas, luz y sonido, sí.
  - Al saltar, el humo hereda solo 0,3 de la velocidad vertical, con tope de 1,5 m/s al caer: si no, se hundía bajo la pista. Se funde con el suelo en 0,35 m; la altura se consulta cada 0,08 s.
  - 3 luces propias, con un 15 % de margen al repartirlas para que no salten de una nave a otra. El chispazo suma a la luz del fuego de su nave. El calor, solo en la tuya y desde fuera.
  - Tope común de bocanadas: de 420 a 1500 (visto en el juego: unas 905). `SevereFire` ajusta también el sonido.
  - Las clases se llaman `SevereDamage…` porque `Wreck…` ya es el siniestro.
- **Tecla**: F2 pone tu nave en nivel 3, solo en RACE.
- **Medido** a 2560 × 1440, sin vsync, antes de los cambios de llamas, humo y cono (después no se ha vuelto a medir): con 3 naves ardiendo, el tiempo por frame no cambia (unos 9 ms). La GPU sí: +1,2 ms, casi todo el humo; **pasa del +0,4 ms de la spec**. Al llegar a nivel 3, tres frames de 17 a 19 ms, causa sin aislar.
- **Equilibrio**: en 64 carreras simuladas llegan a nivel 3 VECTOR 2 veces, BLADE 4 y HAMMER 13, y acaban todas.
- **Trampa**: el ruido con `fract(sin())` da valores distintos a los dos lados de una celda y las llamas salían a cuadros. Con un hash de enteros, no.
- **Sin probar por el agente**: el sonido de oído y el nivel 2 comparado al píxel.

## Destrucción de la nave: etapa 2, cascos rotos (0.53.1)

(misma spec y rama): hecha y validada por el usuario jugando. Las tres naves tienen su casco roto con el material quemado, sobre la pintura que lleven. Solo se ve: la nave se sigue conduciendo. Quedan la destrucción y el cierre.

- **Modelos**: `hull_<nave>_wreck.glb` y su manifiesto, de `art/blender/hull_<nave>_wreck.py` con `art/blender/lib/wreck.py` en común. Triángulos: VECTOR 118.697, BLADE 115.642, HAMMER 128.586 (tope, 130.000). Los cascos sanos no cambian.
- **Se aparta de la spec o la concreta**:
  - **Tripas** de BLADE y HAMMER 2 cm más abajo que en la maqueta: allí asomaban por la chapa.
  - **HAMMER aligerado** en tornillos, tubos, rejillas y bocas de la panza (salía en 160.583), con materiales oscuros juntados.
  - **Vetas de lava**: a cero (la maqueta deja un 5 %). Las derivas de VECTOR con librea comparten malla con el fuselaje: el shader las distingue por su posición sana.
  - Las clases son `Destroyed…`, porque `Wreck…` ya es el siniestro.
- **Cómo va**: cada vértice guarda su posición en el casco sano (UV 3 y 4, en Godot `CUSTOM0.xyz`) y su desgarro (`COLOR.r`). Con eso el shader coloca hollín, rayones y agujeros. Los materiales se copian del casco sano por su nombre, al cargar y al cambiar de pintura. El calor de los bordes baja del 125 % al 42 %.
- **Carga**: solo en RACE y solo tu nave. Los 10 primeros frames se dibuja encogido a un punto para compilar los shaders; sin eso, enseñarlo costaba 1,57 s. Sana, no cuesta nada por frame.
- **Tecla**: Mayúsculas + F2 cambia entre sana y rota. En la etapa 3 destruirá de verdad.
- **Medido** en carrera con 7 rivales, sin vsync: el peor frame al enseñarlo, 14,1 ms en VECTOR, 11,5 en BLADE y 16,5 en HAMMER (sin tocar nada, 9,9, 8,6 y 12,2). GPU, entre −0,1 y +0,3 ms a 2560 × 1440. Carga, de 60 a 80 ms más.
- **Se deja así hasta las etapas 3 y 4**: de noche y desde detrás se ve casi negra (aún no lleva fuego); la sombra de contacto es la de la nave entera; el fuego de nivel 3 sale de los focos sanos; las rozaduras del casco sano no pasan al roto. En cabina no se ve, solo se apagan las luces.
- **Trampas**: los `.glb.import` van sin LOD automáticos, como los sanos. En una sonda, una tecla enviada desde un temporizador con `FlushBufferedEvents` no la ve quien usa `IsActionJustPressed` (la pausa): hay que dejar que llegue sola.
- **Sin probar por el agente**: lluvia, atardecer y túnel, y el casco sano al píxel contra el commit anterior.

## Destrucción de la nave: etapa 3, la destrucción (0.53.2)

(misma spec y rama): hecha y validada por el usuario jugando. Con al menos 1 s en nivel 3, cualquier golpe fuerte destruye tu nave: muro, embestir, recibir, mutuo o siniestro. Cae dando tumbos, la cámara la sigue desde fuera y sale el aviso SHIP DESTROYED. Faltan los efectos y sonidos de la caída y el cierre.

- **Decisión del usuario**: un fuerte que te da un rival en nivel 3 también destruye, como en la spec. Los puntos no cambian (un fuerte recibido sigue sumando 1).
- **Se concreta**:
  - RESTART pone a cero el reloj del nivel 3; F2 lo arranca; F10 lo conserva, y destruida no cambia la nave (el panel de ajuste sí cambia de nombre: solo depuración).
  - Radar, minimapa y clasificación se van con el HUD. Las pantallas del circuito dejan de enseñar tu puesto. En el informe de consola sales la última, con «—».
  - Los pianos cuentan como suelo. La cámara, al girar parada, da la vuelta si topa con el muro.
  - Mientras cae y al pararse, arde con el fuego y el humo del nivel 3; el golpe suena y se ve como un fuerte normal.
  - Aviso en la capa 9, bajo la pausa. Una nave sin casco roto cae con el sano apagado y avisa en consola.
- **Tecla**: Mayúsculas + F2 destruye tu nave (la sube antes a nivel 3). Sustituye al cambio sano / roto de la etapa 2.
- **Medido**: de lado, 3,8–4,2 s y 101–115 m; de frente, 2,1–2,2 s y 14 m; golpe de otra nave a 306 km/h, 6 s y 241 m; siniestro, VECTOR 4,4 s y HAMMER 8 s (se queda un rato de canto). Probado también en el túnel (`circuit_tunnel_test`) y en `test_hills`, porque `circuit_01` es llano y sin túnel.
- **Sin destruirse, nada cambia**: en TIME TRIAL, VECTOR y HAMMER, 3000 frames con tres golpes fuertes, nave y cámara idénticas al bit que en el commit anterior.
- **Frame del golpe**, 5 tomas: al destruirse, el peor de 20,8 a 31,3 ms (mediana 29,6); con un fuerte normal, de 18,6 a 36,2 (mediana 25). **El tirón del primer fuerte ya existía** (24,4–31,5 en el commit anterior): por mirar en la etapa 4.
- **Trampa**: la primera vez que se ejecuta un método de C# hay que compilarlo, y eso costaba unos 4 ms más en el golpe. `JitWarmup` lo hace al cargar la carrera. En una versión exportada no está probado.
- **Se deja así**: los rivales atraviesan la chatarra y pueden tapar la cámara un instante.
- **Sin probar por el agente**: el sonido, de oído.

## Destrucción de la nave: etapa 4, efectos y sonidos, y cierre (0.53.3)

(misma spec y rama): hecha y validada por el usuario jugando. Fogonazo, chispas y polvo en la rotura y en cada golpe, surcos al rojo, mancha quemada, fuego y humo desde los focos de la chatarra, y sus sonidos: rotura, golpes, arrastre, motor que se muere, fuego y metal enfriándose. **Con esto se cierra la spec**; que se destruyan los rivales, en la etapa 5.

- **Se aparta de la spec o la concreta**:
  - Llamas de la chatarra cortas, como las del nivel 3 (decisión del usuario).
  - Junto al muro, la luz de la rotura baja al 20 %: se suma a la del golpe y quemaba la barrera.
  - La sombra de contacto sigue siendo la de la nave sana, al 85 %. Una silueta rota pediría otra textura.
  - Golpes contra el suelo: de 40 variantes, las 3 que menos resuenan en una nota (18, 33 y 39), para que no suenen a madera ni a botella.
- **Inspector**: `DestroyedFire` y `DestroyedSmoke` en `CollisionEffects`, «Destrucción»; un volumen por sonido en `Player`, «Destrucción (sonido)».
- **El tirón del primer golpe fuerte**: .NET compilaba de 200 a 265 métodos en ese frame (11–16 ms) y en el siguiente se compilaba un pipeline. `JitWarmup` compila ahora todo el código del juego al cargar, en un hilo de fondo, y las mallas de los efectos se dibujan a tamaño cero los 10 primeros frames.
- **Medido** a 2560 × 1440, 4 tomas por versión: el frame del golpe, de 23,4–41,4 ms a 13,4–23,2. En la prueba final, con el código ya corregido, de 18 a 21 ms; el peor de toda la caída, 24,2 (HAMMER). GPU con la chatarra parada, igual que antes.
- **Sin destruirse, nada cambia**: TIME TRIAL igual al píxel que el commit anterior (como mucho 2/255), salvo las llamaradas del escape, que salen al azar. El nivel 3 sin destruir no se ha comparado al píxel.
- **Trampas**: la comparación al píxel tiene que fijar el suelo, que se sortea en cada carrera. En una sonda, el clic va con `Viewport.PushInput(evento, true)`: sin el `true`, con la ventana a 2560 × 1440 cae fuera del botón.
- **Se deja así**: HAMMER tarda unos 8 s en pararse tras un siniestro y los rivales pueden tapar la cámara un instante.
- **Sin probar por el agente**: una versión exportada y 3 naves ardiendo a la vez con la chatarra.

## Destrucción de la nave: etapa 5, los rivales, y cierre (0.53.4)

(misma spec, sección 17, y rama): pedida por el usuario tras la etapa 4 («mismo sistema»), hecha y validada por él jugando. Un rival con 1 s o más en nivel 3 se destruye con cualquier golpe fuerte, con la misma regla, caída, efectos y sonidos que tu nave y con su pintura. **Con esto se cierra la spec.**

- **Decisiones**: los restos arden donde paran hasta el final de la carrera y se atraviesan (ni chocan, ni dan rebufo, ni cuentan para la trazada de nadie); salen del radar y del minimapa. El rival baja al final de la clasificación con `OUT`, en el panel y en los resultados; entre destruidos, delante el que cayó más tarde. Sin aviso en pantalla: solo la consola. Los umbrales no se tocan.
- **Se concreta**:
  - `DestructionMargin` y `DestructionTumble` del Inspector valen también para los rivales.
  - Arrastre, fuego y metal suenan en los 3 más cercanos, con tope común con los rivales en nivel 3. Rotura y golpes, en todos, y bajan con la distancia.
  - Restos lejanos: sin llamas ni humo desde 600 m y sin casco desde 1200 m. Efectos de la caída a la mitad desde 80 m; desde 200 m, solo humo. Los surcos se ocultan a los 90 s.
  - Si falta sitio en los topes, manda tu chatarra y luego lo más cercano a la cámara. Entre naves en nivel 3 sin chatarra, como antes.
  - En el informe de consola, los destruidos salen con «—».
- **Tecla**: Ctrl + F2 destruye al rival más cercano.
- **Cuántos caen**, en 64 carreras simuladas de 8 naves sin jugador: 4 en una tanda (3 HAMMER y 1 BLADE) y 1 en otra con distinta parrilla. Los demás acaban siempre.
- **Sin nadie destruido, nada cambia**: en la simulación pura, 64 de 64 carreras idénticas al bit a la 0.53.3.
- **Medido** a 2560 × 1440: con un golpe real contra el muro, 3 tomas, el peor frame de la caída entre 18,6 y 20,0 ms (antes del golpe, 16,5–19,3). Con 3 restos a la vista, +1,3 ms de GPU y el mismo frame medio. Carga, de 67 a 82 ms más; memoria de vídeo, +47 MB como mucho.
- **Trampa**: la memoria de vídeo sube unos 10 MB en cada RESTART y luego se frena. Ya pasaba en la 0.53.3.
- **Sin probar por el agente**: el sonido de oído y las 8 naves destruidas a la vez.

## Color de la estela según la pintura, y cierre (0.54.0)

(`docs/naves-11-estela-color.md`, rama `feature/trail-paint-colors`): hecha y validada por el usuario jugando. La estela sale del color de la pintura, en tu nave y en los rivales, y con boost pasa entera a naranja o, en las 20 pinturas cálidas, a azul eléctrico. Forma, largo, ancho y shader, sin tocar. **Con esto se cierra la spec**: la etapa 2 (cuerpo de día) no se hace, porque el usuario ve bien el color de día.

- **Sin apartarse de la spec**: `TrailBoostMix` 1 y `TrailColorEvenness` 0,55, en el grupo Estelas del `Player`; valen también para los rivales.
- **Se concreta**: la pareja se calcula al montar la nave o al cambiar la pintura (también con F5 y F10), no en cada frame. Al cambiarla, la estela ya dejada cambia entera al momento.
- **Comprobado en el juego**, de noche: los 7 rivales con el color de su pintura, F5, F10, otra carga de la carrera y el boost de VECTOR, de rojo a naranja. Sin errores.
- **Trampa**: la carrera empieza sin cargas de boost; una sonda que quiera verlo tiene que bajar `BoostRechargeTime` solo en ejecución.
- **Sin probar por el agente**: el boost azul en el juego (solo lo cubren los tests), la lluvia y el rendimiento. De día lo ha mirado el usuario.

## Rastro en pista: etapas 0 y 1 (0.55.0)

(`docs/naves-10-rastro.md`, rama `feature/track-wake`): hecha y validada por el usuario jugando. Cada nave levanta agua o polvo y deja una marca en la pista, tu nave y los rivales. Faltan las explosiones (2), el aterrizaje (3) y el sonido y cierre (4).

- **Decisión del usuario** (prueba de 3.3): el doble de nubes con la mitad de opacidad, `WakeCloudSplit` 2. Solo afecta al polvo.
- **Se aparta de la spec**:
  - La nube usa `PuffTexture`, la de la maqueta, y no `CloudTexture`: su canal de ruido es el que la deshace con la edad.
  - La luz de la ambientación sobre el rastro es más fuerte que en `fxLight` (`WakeLighting`): con la de la maqueta, el polvo de HAZE casi no se veía.
- **Se concreta**:
  - Partículas sin estado: se escriben una vez al nacer y el shader las mueve. Nacen en el paso de física.
  - Nada pasa de la barrera: el camino de cada partícula se corrige también a un cuarto y a la mitad (por dentro de una curva, la recta cortaba la esquina) y la marca se corta en el shader.
  - Agua o polvo se decide al montar la carrera. Los ajustes del grupo «Rastro» del `Player` se leen también ahí.
- **Medido** a 1600 × 900, sin vsync y con 8 naves, rastro puesto y quitado en la misma carrera: 0,2 ms de GPU como mucho y ningún pico nuevo. Con todo a tope y boost, 1080 nubes, 1949 gotas y 612 marcas (límites 1500, 4000 y 1200).
- **Trampas**:
  - Pasar un array a `SetShaderParameter` crea otro nuevo en cada llamada. Las llamas de las 8 naves van en matrices (`Projection`).
  - En la suite, `The_longest_hit_takes_less_than_25_ms` y `Mix_does_not_allocate`, de audio, fallan a ratos y pasan al repetirlas. La primera falla igual en la 0.54.0.
- **Se deja así**: sobre un piano la marca puede flotar hasta unos 19 cm, y un rival dentro de un túnel, visto desde fuera, lleva el rastro con luz de sol.

## Rastro en pista: etapa 2, explosiones (0.55.1)

(misma spec y rama): hecha y validada por el usuario jugando. Explosiones de agua, polvo y chispas al pasar por zonas ocultas sorteadas en cada carrera, en tu nave y en los rivales. Faltan el aterrizaje (3) y el sonido y cierre (4).

- **Se concreta**:
  - La explosión sale paso a paso durante sus 0,12–0,16 s desde donde está la nave, no de golpe.
  - Sus partículas se llevan casi toda la velocidad de la nave y pasan de los 100 m: van rectas y se acaban al llegar a la barrera. Por fuera de una curva queda más pobre.
  - El toque va a los muelles de la marcha (`RideMotion.Touch`) y no a los de los choques (`AddImpulse`), que no llegan a la cabina.
  - Un rival a más de 150 m suelta la mitad y a más de 300 m no explota ni cuenta, como el rastro.
  - Gravedad, freno y rebote de las chispas van por chispa (`Spark.Gravity`, `Drag`, `Bounce`); a 0, los de los choques, que no cambian.
- **Depuración**: F1 fuerza una explosión en tu nave (en seco, por turno, polvo, chispas y las dos). En F9, `WAKE ZONES` dibuja las zonas y `BURSTS` las cuenta por nave.
- **Medido** a 1600 × 900, sin vsync y con 8 naves, forzando una cada 0,6 s: +0,46 ms por frame como mucho, y la primera explosión, sin pico (12,3 ms el peor de sus 20 frames). En seco, un solo frame de 16,7 ms frente a 13,1 sin explosiones. El toque baja el casco de 40 a 53 cm a los 0,17 s.
- **Trampa**: `_UnhandledKeyInput` no recibe un `InputEventAction`; una sonda tiene que mandar la tecla (`InputEventKey`).

## Rastro en pista: etapa 3, aterrizaje (0.55.2)

(misma spec y rama): hecha y validada por el usuario jugando. Al caer de un salto, agua o polvo del suelo en vez de las nubes grises de `efectos-3-aterrizaje` 4, en tu nave y en los rivales. Falta el sonido y el cierre (4).

- **Se concreta**:
  - Lo lanza `WakeView` con `BurstEmitter.Land`, antes del paso de las explosiones. No cuenta en F9 y, mientras dura la espera normal, no salta ninguna zona.
  - En cabina nace 7 m por delante, como las explosiones. En HAZE, una caída fuerte pone un velo un momento también en el centro; la pista se sigue viendo.
  - La fuerza, 0,3 y 0,8, en `BurstLandingMedium` y `BurstLandingStrong`, grupo «Rastro» del `Player`.
  - Se quita el polvo de `LandingFx` con sus ajustes, y de `SmokeStyle` lo que solo usaba él (alto y tope en la barrera).
- **Medido** en TEST HILLS sin vsync, con 8 naves: el peor frame tras la caída, a 1–4 ms del peor de justo antes. Los frames sueltos de 26–27 ms del circuito salen igual con el efecto a cero.
- **Trampa**: las pruebas `It_makes_no_garbage` fallaban a ratos al correr con otras, sin basura de verdad: miden la tanda más limpia de varias.
- **Sin ver por el agente**: una caída media en el juego; el piloto cae siempre fuerte (11–12 m/s).

## Rastro en pista: etapa 4, sonido, y cierre (0.55.3)

(misma spec y rama): hecha y validada por el usuario jugando. El rastro y las explosiones suenan, en tu nave y en los rivales. Con esto la spec queda cerrada.

- **Valores finales**, los de la spec, sin cambios del usuario: `WakeVolume` 1, `BurstVolume` 1, `WakeCabin` 1,7 y `BurstCabin` 1,9, grupo «Rastro» del `Player`. Se leen en marcha y valen también para los rivales.
- **Se concreta**:
  - El ruido blanco va a ±0,5 y el paso alto lleva Q de 1 dB, como en la maqueta. La `I` que mueve el tono se queda en 1,2, también como ella: con boost y derrape pasa de 2.
  - En los rivales va por el camino de siempre (túnel, distancia, cabina y `tanh`), sin la ley de lejos de los golpes.
  - Con 3 explosiones de rivales sonando, una más cercana corta la más lejana; si no lo es, no suena.
- **Comprobado contra la maqueta**: con la misma semilla, las explosiones coinciden en las muestras comparadas; el rastro, a ±0,2 dB por octava.
- **Medido**: 1,3 ms (agua) y 1,5 ms (polvo) por segundo de sonido y nave, unos 0,2 ms por frame con 8 naves a 60 fps, en Debug. En carrera, puesto y quitado: entre −0,1 y +0,4 ms, dentro del ruido de la medida.
- **Queda sutil**: a su volumen, el rastro va muy por debajo del motor.
- **Trampa**: con `--audio-driver Dummy` el generador se queda sin muestras todo el rato y lo grabado sale con huecos y más bajo. Vale para saber si algo suena, no para medir niveles.

## Amber City 1, prueba del trazado: etapas 0 y 1, inventario y circuito (0.56.0)

(spec `docs/circuito-amber-1-trazado.md`, rama `feature/amber-city-layout`): hechas, con el visto bueno del usuario a la etapa 1. Amber City se puede conducir (`amber_city_layout`, TEST). **El trazado todavía no está validado**: los retoques van en la etapa 3.

- **Se aparta de la spec o la corrige**:
  - Farolas de mástil (`PostStyle = 1`), decisión del usuario: el `.tres` traía pórticos y solo salían 35. Ahora, 139. Hay que llevar el cambio al editor de circuitos.
  - La pista equivocada (2.1) salía también en las chispas entre naves, las marcas de derrape y el aterrizaje, que buscaban sin altura. Ahora la altura es obligatoria en `NearestIndex` y `SurfaceUnder`.
  - Haces: atraviesan la pista de abajo dos, no tres. El izquierdo de s 3.780 pasa a 1,7 m del canto y se quita también, con 3 m de margen (`AnchorField.CrossingMargin`).
  - La parrilla y la meta están en llano, no en pendiente (3.4).
- **Un circuito se pisa a sí mismo** si dos tramos a más de 100 m de vuelta pasan a menos de 45 m en planta y a más de 5 m de altura (`TrackFrame.CrossesItself`). En los otros cuatro, los tramos no bajan de 83 m: siguen por el camino de siempre.
- **En el juego**, con el piloto: 3 vueltas con cada nave, RACE de 3 vueltas con 7 rivales, destrucción encima del cruce y un fantasma sintético por los dos niveles, sin fallos.
- **Medido** (1920 × 1080, 8 naves, sin vsync, dos tomas): media de 6,0 y 6,4 ms (`circuit_01`, 6,0 y 6,5), peor frame de 23,0 y 22,3 ms (39,7 y 30,9). La pista tarda 14,0 s en cargar, frente a 8,1: crece con la longitud. Los pilotos, 0,6 s.
- **Sin tocar**: el sonido elige qué golpes y roces suenan por distancia en planta, así que en el cruce un rival de la otra pista cuenta como pegado.
- **Trampas**:
  - En un script `SceneTree`, los nodos añadidos en `_initialize` no han hecho `_ready` todavía: leerlos en el primer paso.
  - Con la variable `APPDATA` cambiada, Godot usa otra carpeta de datos: las pruebas no tocan los archivos del usuario y se pueden lanzar varias a la vez. La caché de shaders empieza vacía: para medir, tomas de calentamiento en esa misma carpeta.

## Amber City 1, prueba del trazado: etapa 2, ajuste de las naves (0.56.1)

(misma spec y rama): hecha y validada por el usuario, que ha elegido valores. Bloque `GLOBAL` en F9, solo en depuración y solo para tu nave.

- **Valores elegidos** («en principio»: si nota algo, se cambian). El juego no los lleva: pasan en su propia spec, antes del circuito definitivo.

| Fila | `GLOBAL` | VECTOR queda en |
|---|---|---|
| TOP SPEED | 152 % | 602 km/h |
| ACCELERATION | 230 % (tope del deslizador) | 57,5 m/s² |
| BRAKE | 100 % | 45 m/s² |
| TURN | 90 % | 67 °/s |
| GRIP | 150 % | 7,5 |
| COAST DRAG | 70 % | 3,5 m/s² |
| BOOST | 150 % | +150 km/h |

- **Con ellos**, por el centro y sin peralte (calculado): las curvas 5 a 8 se pasan a unos 425, 413, 388 y 446 km/h; la 4, justo a fondo. Por mirar: el salto, más largo, puede caer ya en la curva 9.
- **Se aparta de la spec**: si en una vuelta se ha tocado `GLOBAL` y se cruza la meta por encima de la punta de hoy, o con un boost en marcha, la siguiente tampoco vale para récord. Si no, saldría con ventaja.
- El panel pasa a dos columnas, porque no cabía de alto. En RACE, los textos de los rivales se siguen saliendo por la derecha.
- **Siguen absolutos**, y habrá que revisarlos al pasar los valores al juego: umbrales de derrape (120 y 60 km/h), de golpe (30, 90 y 220) y de aterrizaje, lo que se pierde por encima de la punta (20 km/h por segundo), rastro y explosiones (hasta 396 km/h) y el sonido de las bocas de sustentación.
- **En el juego**: con `TODAY`, tres vueltas del piloto con VECTOR idénticas a las de 0.56.0. Con `FAST`, ni una vuelta ni una carrera entera guardan nada, y una vuelta limpia después sí. El bloque sigue puesto al volver a montar la carrera.

## Amber City 1, prueba del trazado: etapas 3 y 4, trazado versión 2 y cierre (0.56.2)

(spec 1.2, misma rama): **trazado validado por el usuario el 2027-01-02**, con la versión 2 del `.tres` (sección 5.2), que entra tal cual salió del editor: 7.827 m, 13 curvas, cruce en s 1.816 por abajo y 4.151 por arriba. Los mástiles ya vienen en el archivo.

- **`FAST` son los valores elegidos en la etapa 2** (decisión del usuario): BRAKE 100 % y TURN 90 %, no el 90 % y el 67 % que traía la spec 1.2. Corregido en la spec del repo. Topes nuevos: punta 200 %, aceleración 400 %, agarre 200 %. La fila `SLOPE` no se hace.
- **En el juego** (piloto, con los valores de hoy): tres vueltas con cada nave, carrera con 7 rivales, nave destruida sobre el cruce y fantasma por los dos niveles, bien. A 602 km/h solo lo ha conducido el usuario.
- **Rendimiento** (8 naves, 2560×1440, dos tomas): media de 7,5 y 7,1 ms, frente a 6,9 y 8,7 del trazado viejo; no se ve que empeore. `circuit_01` da 6,6 y 6,5. Frames de más de 16,7 ms: 11 y 21, frente a 4 y 2 de `circuit_01`. Peor frame, 21 y 45 ms frente a 42 y 17. La pista carga en 16,2 s (14,2 la versión 1).
- **Sin explicar**: Godot se ha cerrado dos veces con 0xC0000005, en el mismo punto del ejecutable, al salir de una carrera de prueba sin ventana y con los datos ya guardados. No se ha visto jugando.
- **Trampa**: las sondas y guiones guardados llevan las distancias del trazado; al cambiarlo hay que revisarlos todos. El criterio del fantasma dio un fallo falso por eso.
- **Lo siguiente**: la spec que pasa los valores al juego (naves, piloto, rivales, equilibrio, umbrales y sonido) y, después, la del circuito definitivo.

## Pendiente

- `docs/naves-disenos.md` no recoge todavía las cabinas elegidas. El resto de opciones del menú (CHAMPIONSHIP, HANGAR), Reajustar la dificultad de los rivales con circuitos nuevos (decisión del usuario).
