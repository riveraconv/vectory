# VECTORY — Spec: Sonido 1c · Motor fijo 5-B

Versión 1.0 · 2026-12-01 · Estado: **definido, listo para implementar**

Spec corta. Con la spec `sonido-1b-motores-sinteticos` se probaron los 25 combos en el juego, y el elegido es el **5-B · AFTERBURNER + ANTIGRAV**. Esta spec lo **deja fijo** con sus volúmenes y **limpia** lo que ya no hace falta: los otros 8 motores, el selector de depuración y el motor por grabaciones de la spec 1.

El sonido no cambia respecto a lo que suena hoy con el 5-B y estos volúmenes. Es **solo limpieza y valores por defecto**.

Maqueta de referencia: la misma de la 1b, **`sonido-motor-sintetico.html`**, con el combo **5-B** y los volúmenes de abajo.

Rama: `feature/audio-synth-5b`, que sale de `develop` con la 1b integrada. Versión: el siguiente **patch** sobre la que haya al empezar. Se sube en el commit de la última etapa.

Todo lo demás del documento maestro sigue aplicando: principios, flujo por etapa, SOLID, pruebas y commits tras validación.

---

## 1. Valores fijos

| Capa | Volumen |
|---|---|
| Motor avión · **5 AFTERBURNER** | **120 %** |
| Motor nave · **B ANTIGRAV** | **75 %** |
| Thruster | **70 %** |
| Silbido | **100 %** |
| Boost | **100 %** |
| Antigravedad | **100 %** |

- Las seis capas, **encendidas**.
- `master` sigue en **0,7**.
- Los **rivales** usan los mismos dos motores con estos volúmenes (120 % y 75 %) × 0,87, como en la sección 9 de la 1b. Su thruster sigue con ganancia fija 0,15 · `te`.
- **BLADE y HAMMER** suenan igual que VECTOR hasta que tengan su propia spec.

Los volúmenes de las capas y su encendido quedan como **parámetros en el Inspector**, en el bloque «Sintetizador» del objeto de ajustes de sonido, con estos valores por defecto. Las próximas specs de sonido se apoyan en ellos.

## 2. Etapa 0 · Inventario

El agente mira y apunta en un **informe corto**, sin cambiar nada:

1. Qué hay de la 1b: catálogo de motores, combos, panel de depuración, `AudioDebug`, `user://audio_debug.cfg` y el texto «COMBO».
2. Qué queda de la spec 1 sin uso: mezclador granular, carga de WAV, `vectory_audio_vector.zip` y los WAV dentro del proyecto, y sus pruebas.
3. Si algo de lo anterior lo usa otra parte del juego, aparte del sonido.
4. Si los efectos de bus de la spec 1 (paso bajo «tono», cabina) siguen en `default_bus_layout.tres` aunque estén en bypass.

**Si algo es dudoso, se pregunta antes de seguir.**

## 3. Etapa 1 · Fijar el 5-B y quitar el selector

1. El **catálogo** se queda solo con **AFTERBURNER** y **ANTIGRAV**, con sus valores de la tabla 4.7 de la 1b. Se borran los otros 8 algoritmos y la lista de combos.
2. El sintetizador de tu nave y el de los rivales usan siempre AFTERBURNER como motor avión y ANTIGRAV como motor nave. Desaparece el cambio de motor en marcha.
3. Se borran el **panel de depuración**, el parámetro `AudioDebug`, el texto «COMBO», las teclas F9, Re Pág y Av Pág y el botón de la esquina.
4. Se deja de leer y guardar `user://audio_debug.cfg`. Si el archivo existe en el equipo, se ignora: no hace falta borrarlo.
5. Los volúmenes y el encendido de las capas salen del Inspector (sección 1).
6. Las pruebas de la 1b que eran de los combos y el selector (10–12) se quitan. Las del sintetizador se adaptan a los dos motores que quedan.

## 4. Etapa 2 · Quitar el motor por grabaciones

1. Se borran el **mezclador granular**, la **carga de WAV**, la tabla de nivel y sus pruebas.
2. Se borran los WAV (`vector_motor.wav`, `vector_ralenti.wav`, `vector_thruster.wav`) y sus `.import` del proyecto. El zip original no se toca si está fuera del proyecto.
3. Se quitan de `default_bus_layout.tres` los efectos de la spec 1 que estaban en bypass en `EnginePlayer` y `EngineRivals`. Los buses se quedan, sin efectos. El compresor de `Master` sigue.
4. Se quitan de los ajustes de sonido los parámetros que solo usaba el motor granular.
5. Si algo de esto lo usaba otra parte del juego (inventario, punto 3), se pregunta antes de borrar.

## 5. Pruebas

### Pruebas unitarias mínimas

1. El catálogo tiene exactamente AFTERBURNER y ANTIGRAV, con los valores de la 1b.
2. Los ajustes por defecto dan los volúmenes de la sección 1 y las seis capas encendidas.
3. Las pruebas del sintetizador de la 1b (1–9) siguen pasando con los dos motores.
4. El sintetizador de rival: sin NaN, dentro de −1…1, y silencio a más de 400 m.
5. Las pruebas de Doppler, distancia y soplido siguen pasando.

Las demás pruebas del proyecto siguen pasando.

### Prueba manual

**Etapa 1**
1. TIME TRIAL y RACE: suena igual que el 5-B con estos volúmenes en la 1b.
2. No hay panel, ni texto de combo, ni respuesta a F9, Re Pág o Av Pág.
3. Cambiar en el Inspector el volumen de una capa: se nota en el juego.

**Etapa 2**
4. El juego arranca sin errores ni avisos de recursos que faltan.
5. Suena igual que en la etapa 1, en persecución y en cabina, con y sin rivales.
6. En Android, igual, sin cortes ni chasquidos.

## 6. Etapas

| Etapa | Qué entra | Cierre |
|---|---|---|
| **0 · Inventario** | Sección 2 | Informe corto. Sin commit |
| **1 · Fijar el 5-B** | Secciones 1 y 3 | Pruebas 1–5 · Prueba manual 1–3 · Commit `refactor:` |
| **2 · Quitar grabaciones** | Sección 4 · versión | Pruebas 1–5 · Prueba manual 4–6 · Commit `refactor:` |

No se empieza una etapa sin validar la anterior.

## 7. Fuera de alcance

Las mejoras del sonido, que van en sus propias specs y por este orden:

1. Soltar gas y frenar.
2. Reacción a la pista: aire, aterrizaje y túneles.
3. Boost más espectacular.
4. Punta sostenida.
5. Estéreo.
6. Daños.
7. Arranque en parrilla.
8. Motores de BLADE y HAMMER.
