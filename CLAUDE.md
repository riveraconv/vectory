# VECTORY

Juego de carreras futuristas con estética vectorial/wireframe de los años 80. Godot .NET (C#), renderizador Forward+, para Windows/PC. Vista principal desde cabina, con cámara alternativa en tercera persona (tecla C).

## Dónde está cada cosa

Este archivo es solo lo que vale para cualquier tarea. Lo demás está aparte y **se lee cuando hace falta**, no siempre:

- **Specs**: en `docs/` (por ejemplo `docs/boost.md`). Donde lo indiquen, mandan sobre el documento maestro.
- **Historial**: `docs/historial.md`. Lo hecho etapa por etapa, con las **decisiones que se apartan de las specs**, lo medido y las trampas ya resueltas, un apartado por spec. **Antes de tocar un sistema, lee su spec y su apartado del historial** (busca el nombre de la spec). Si el historial contradice una spec, manda el historial: son decisiones validadas por el usuario.
- **Arquitectura en detalle**: `docs/arquitectura.md`. Qué hace cada clase de cada carpeta, escenas, circuitos, qué cubren los tests y cómo probar sin el usuario (sondas, capturas, comparaciones al píxel). Léelo cuando necesites saber qué existe y dónde, o antes de una prueba automática.
- **Diseño completo**: `docs/VECTORY_Documento_Maestro.txt`. Para decidir algo de diseño o de alcance.
- **Maquetas y prototipos**: `designs/` (no `design/`, aunque alguna spec lo diga).

## Cómo trabajamos

- El usuario no escribe código a mano: tú escribes el código. Entrega **archivos completos y listos para usar**, nunca fragmentos sueltos.
- No inventes código ni APIs. Si no estás seguro de algo de Godot o de C#, dilo y compruébalo.
- Entregas pequeñas y fáciles de validar. Primero base funcional, luego mejorar, luego ampliar. Las specs van por etapas: no se empieza una sin validar la anterior.
- Decide tú lo técnico secundario. Pregunta solo ante un bloqueo real o una decisión de producto que no se pueda deducir. Si algo de una spec es dudoso, pregunta antes de seguir.
- No amplíes el alcance por iniciativa propia ni añadas funciones "por dejarlas preparadas".
- No declares algo terminado solo porque compile. Di qué has probado, qué queda pendiente y qué limitaciones conoces.
- No refactorices ni reformatees archivos ajenos a la tarea. Conserva lo que ya funciona. Los commits de refactor sin cambios para el jugador llevan el prefijo `refactor:`.
- **El usuario prueba el juego a mano** (conducción, cámara, HUD). Los tests automáticos no sustituyen eso.
- **Los commits los hace el usuario, siempre.** Cuando una etapa está validada, avisa de que toca commit, di qué entra y sugiere el mensaje (en inglés, descriptivo, un commit por etapa). No hagas `git commit` tú.
- El usuario habla en español, de forma informal y directa. Responde en español. Textos del juego y mensajes de consola (`[Race] ...`) en inglés; comentarios del código en español.

## Arquitectura

- El juego arranca en el menú principal (`scenes/MainMenu.tscn`). Los selectores (circuito, nave, pintura) y SETTINGS van dentro de la escena del menú; la carrera es `Main.tscn` (en la raíz), montada por código desde `Game/Main.cs`. Modo, circuito, nave y dificultad pasan por `Game/GameSession`. Todo cambio de escena pasa por `Game/SceneChanger`.
- Cada circuito es un `TrackDefinition` en `circuits/`. Se añaden en `CircuitCatalog`.
- Los nodos de Godot (`Player`, `Track`, `Hud`, `CollisionEffects`...) solo **conectan piezas** y dibujan. Las reglas viven en clases puras sin dependencia de Godot (`System.Numerics`), para probarlas con xunit.
- SOLID sin sobreingeniería. Pruebas unitarias cuando haya lógica que lo justifique.
- Los parámetros de ajuste van como `[Export]` en el Inspector, agrupados, y sus valores definitivos pasan a ser los valores por defecto del código. Excepción: lo propio de cada nave (`ShipTuning`, encuadre de las cámaras, semiancho de colisión, perfil visual) sale de su definición (`ShipDefinition`), no del Inspector.
- Física sin el motor de Godot: la nave, las barreras y los contactos entre naves son lógica propia respecto al eje de la pista (`ShipPhysics`, `BarrierCollision`, `ShipContactSolver`).

Carpetas de `scripts/` (detalle en `docs/arquitectura.md`): `Circuit/` (pista, barreras, carrera, clasificación), `Autopilot/` (piloto y trazada, base de los rivales), `Balance/` (simulador de equilibrio, puro), `Audio/` (sonido del motor sintetizado, tu nave y rivales), `Rivals/` (pilotos, perfiles, dificultad, rivales en carrera), `Contact/` (choques entre naves, rebufo), `Radar/` (radar y minimapa), `Effects/` (efectos de choque, derrape, aterrizaje, humo y fuego de daños), `Settings/`, `Core/` (`Palette`, `TimeFormat`, `VersionFormat`), `Game/`, `Ghost/`, `Records/`, `Menu/`, `Ship/` (naves, física, cascos y cabinas 3D, daño), `UI/`. En la raíz, `tools/` (`BalanceRunner`) y los tests en `Vectory.Test/`.

## Estilo visual

- Circuitos (lo que no es pieza del kit), efectos, menús y HUD de las esquinas: solo líneas y aristas luminosas, fondo oscuro, bloom moderado. Entorno de la carrera: cielo, luz y megaciudad sólida según la ambientación (`circuits/ambience/`), también de día y al atardecer. Piezas del kit de circuito: sólidas con PBR (`shaders/track_kit/`); los túneles son piezas del kit (`tunnel_wipeout`), con PBR como el resto. Naves y cabinas: 3D realista con PBR, cada nave con su estilo (VECTOR carreras, BLADE militar, HAMMER industrial) y su paleta propia.
- **`Palette.cs` es la única fuente de colores.** No escribas colores a mano en otros scripts. Verde, rojo y amarillo solo para el delta de TIME TRIAL y los daños; blanco solo para mezclar en destellos y la marca de parrilla del jugador.
- Respeta el estilo de indentación de cada archivo.

## Comandos

- Compilar: `dotnet build` en la raíz. Tests: `dotnet test` dentro de `Vectory.Test` (todos tienen que pasar; si alguno falla, averigua si el fallo es del test o de la lógica). La salida de `dotnet` puede salir en español.
- Solo se testea la lógica pura. Lo que depende de nodos o recursos de Godot lo valida el usuario jugando.
- Godot 4.7.2 mono: `D:\Programas\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`.
- Blender 5.2.3 LTS: `D:\Programas\Blender\blender.exe`. Los scripts de `art/blender/` son la fuente de cabinas y cascos 3D; el `.blend` se regenera.
- Cómo arrancar el juego sin ventana, sondas, capturas y comparaciones al píxel: `docs/arquitectura.md`, «Herramientas y pruebas automáticas».

## Herramientas

## Python

- Python 3.13 instalado en el sistema y en el PATH (`python`, `pip`).
- Úsalo para herramientas fuera de Blender: comprobar manifiestos `.manifest.json`, comparar dos ejecuciones de un script del kit, generar o revisar datos de prueba, pequeñas utilidades.
- Los scripts del kit de circuito (`art/blender/kit/*.py`) **no** se ejecutan con este Python: se lanzan siempre con Blender (`blender -b --factory-startup --python ...` o `run_kit.ps1`), que usa el suyo.
- Paquetes: instálalos con `pip install --user <paquete>` y apunta aquí cuáles se han instalado y para qué. No metas un `venv` en el repo sin avisar.
- Instalados: Pillow (recortar, juntar y comparar capturas de las pruebas; también lo usa `tools/make_atmosphere_luts.py`).
- `tools/make_atmosphere_luts.py`: genera las LUT de la atmósfera desde el JSON de la maqueta (`docs/circuito-atmosfera-lut/atmosfera-valores.json`) en `circuits/ambience/lut/`, con `--neutral` también la neutra. Muestreo centrado para Godot. Uso en su docstring.
- `tools/make_hull_extremes.py`: saca de los `.glb` los puntos extremos de los cascos (`scripts/Ship/HullExtremes.cs`). Hay que repetirlo si cambia un casco.
- `tools/make_hull_shapes.py`: saca de un `.glb` los contornos de choque, listos para pegar en `scripts/Ship/HullShapes.cs`. Para naves nuevas o si cambia un casco (una prueba avisa).
- Ningún script de Python forma parte del juego: el juego sigue siendo Godot + C#.

## Reglas que no se pueden romper

- **Archivos del usuario**: antes de cualquier prueba automática que pueda completar una vuelta, una carrera, cambiar GHOST o salir de SETTINGS, aparta `records.json`, la carpeta `ghosts` y `settings.json` (en `%APPDATA%\Godot\app_userdata\VECTORY\`) y devuélvelos después. El usuario tiene récords reales.
- **Rendimiento**: que no haya tirones es muy importante para el usuario. Mide el peor frame y los frames lentos, no los FPS medios. Nada de capturas ni `GD.Print` dentro de lo que se mide.
- **Sin basura por frame**: en lo que corre cada frame o cada paso, nada de textos en llamadas a Godot que piden `StringName` (van como `static readonly StringName`), nada de `foreach` sobre interfaces, LINQ ni lambdas, y nada de arrays de Godot nuevos (búferes fijos, `MultiMesh` con `RenderingServer.MultimeshSetBuffer`).
- **Nada de cambiar de shader en plena carrera** (compila pipelines y da un pico): deja el efecto siempre puesto y cambia solo su valor o su textura.
- **La firma de `circuit_01` no se puede cambiar** (se perderían los fantasmas): su trazado, su ancho y sus checkpoints son fijos.
- **Equilibrio**: VECTOR gana S4 por 0,033 s; un cambio pequeño en cualquier nave se lo puede quitar. Lo vigila el test `The_definitions_pass_the_mandatory_rules_in_circuit_01`.
- **Cambio sin efecto visible**: si un cambio no debe tocar lo que se ve, compruébalo al píxel contra el commit anterior (cómo, en `docs/arquitectura.md`).
- **Lo de fuera de la nave, oído desde cabina, va con filtro** (`CabinFilter` en tu nave, su cabina en los rivales): golpes, roces, aterrizajes y lo que venga. El núcleo, las capas y el núcleo 2 llevan su propio tratamiento de cabina.
- **Teclas de depuración** (solo con `OS.IsDebugBuild()`): F1 explosión de la pista en tu nave, F2 / Mayúsculas + F2 / Ctrl + F2 nivel 3 de daños, destruir tu nave y destruir al rival más cercano (en RACE), F3 / Mayúsculas + F3 trompo y siniestro, F4 cámara orbital, F5 / Mayúsculas + F5 pintura, F6 naves de prueba, F7 piloto, F9 panel de ajuste, F10 cambiar de nave, F11 volcar valores, F12 restablecer. F8 no se usa (Godot detiene el juego con ella).

## Estado

- Versión **0.56.1**. En curso: `docs/circuito-amber-1-trazado.md` (prueba del trazado de Amber City; etapas 1 y 2 hechas, siguiente la 3, retoques del trazado que pida el usuario; valores de nave elegidos, en el historial, todavía fuera del juego; el circuito definitivo no se empieza hasta que el usuario valide el trazado). Última cerrada: `docs/naves-10-rastro.md` (rastro en pista: agua, polvo y marca, explosiones, aterrizaje y su sonido, en tu nave y en los rivales). Antes, `docs/naves-11-estela-color.md` (la estela sale del color de la pintura, en tu nave y en los rivales; sin la etapa 2). La anterior, `docs/naves-13-destruccion.md` (el daño 3 nuevo, los cascos rotos y la destrucción con un golpe fuerte en nivel 3, en tu nave, que acaba la carrera, y en los rivales, que quedan `OUT`). Antes, `docs/naves-12-choques.md` (los golpes giran la nave, trompo, siniestro desde 220 km/h de choque, y sus cámaras, efectos y sonido). Antes, `docs/naves-9-colision.md` (choque con el contorno del casco, contra el muro y entre naves; de frente se queda en el muro y ya no hay recolocación; cómo sacar el contorno de una nave nueva, en `docs/arquitectura.md`). Antes, `docs/naves-8-movimiento.md` (movimiento del casco en marcha, en tu nave y en los rivales, y vida de las cámaras; cómo añadirlo a una nave nueva, en `docs/arquitectura.md`). El detalle de todo lo hecho, en `docs/historial.md`.
- Capas de pantalla en carrera: visión túnel 1, cabina 3D 2, HUD 3, pausa 10, depuración 11.
- El resto de `docs/efectos-velocidad.md` (FOV +14°, partículas de las toberas) sigue **sin implementar**. No se tocan hasta que el usuario lo diga.
- Pendiente: CHAMPIONSHIP y HANGAR del menú, `docs/naves-disenos.md` sin las cabinas elegidas, reajustar la dificultad de los rivales cuando haya circuitos nuevos; las mejoras del sonido, por el orden de `docs/sonido-1c-motor-5b.md`, 7, y el grupo AUDIO de SETTINGS.

## Al cerrar una etapa

Justo antes de que toque el commit, pídeme permiso para apuntarla y:

1. Añade su apartado al final de `docs/historial.md`, **corto**: qué se hizo, en qué se aparta de la spec (decisiones del usuario), lo medido y las trampas nuevas. No repitas lo que ya dice la spec.
2. Si entra una clase o una carpeta nueva, una línea en `docs/arquitectura.md`.
3. En este archivo, solo si cambia algo general: la versión y la última spec en **Estado**, una regla nueva en **Reglas que no se pueden romper** o un comando. Este archivo tiene que seguir siendo corto.

## Subagentes

Hay subagentes en `.claude/agents/`. El agente principal hace el trabajo, delega cuando compensa y, al cerrar la etapa, apunta lo hecho como dice «Al cerrar una etapa» (los subagentes no editan este archivo).

- **Tresde** (Blender): modelado y exportación .glb vía Blender MCP, siguiendo la spec. Blender tiene que estar abierto con el addon MCP conectado.
- **Kody** (código): implementación C#/Godot de una spec o un paso de ella.
- **Allan** (investigador): dudas técnicas; devuelve opciones, no decide.
- **Texter** (test de código): build, pruebas unitarias y revisión del cambio contra la spec.
- **Quax** (test del juego): arranca el juego en segundo plano y analiza logs.

Cada subagente tiene que ponerse en contexto desde cero, así que delega solo lo grande y separable: el modelado a Tresde, una etapa completa a Kody, una investigación amplia a Allan. Lo que se resuelva con pocas lecturas o ediciones, hazlo tú. Da el encargo completo a la primera y no rehagas lo que te devuelvan.
La revisión de otro agente es fija: todo cambio de código de una spec, lo escriba Kody o tú, pasa por Texter y después por Quax. Si falla algo, vuelve con el informe a quien lo escribió. Las piezas 3D, una vez integradas, pasan por Quax, que comprueba que cargan.
Las maquetas y las decisiones de diseño se hacen fuera (chat de Claude), no aquí.
Nadie hace commits: git lo lleva el usuario a mano.

### Material nuevo
Claude (chat) deja lo nuevo en C:\Users\Endeavour\Desktop\VECTORY components:
- Specs/ → specs (.md). Pasan a docs/ del repo.
- Designs/ → maquetas y fichas (.html). Pasan a designs/ del repo.
- Sound/ → material de audio.
- Tracks/ → referencias de circuitos.
Antes de trabajar una spec, comprueba si hay versión nueva ahí. Copia lo nuevo al repo antes de empezar.
**Los archivos nuevos de una spec (specs, inventarios, maquetas, fichas, catálogo) van siempre en la rama nueva donde se va a trabajar**, nunca en la rama anterior. Antes de escribir o copiar nada, mira en qué rama estás; si aún es la de la spec anterior o `develop`, pide al usuario que cree la nueva y espera.

### Datos para los testers
- Ejecutable de Godot (.NET): `D:\Programas\Godot\Godot_v4.7.2-stable_mono_win64\Godot_v4.7.2-stable_mono_win64_console.exe`
- Escena principal: <"res://scenes/MainMenu.tscn">
