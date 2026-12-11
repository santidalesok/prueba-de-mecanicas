# Volley Tactics – revisión de gameManager.cs y ClickHandler.cs

## Causa raíz del multijugador roto

Cada jugada se ejecutaba **solo en el cliente que hacía clic** (coroutine local + `Random` local) y el otro cliente dependía de que la pelota/personajes se sincronizaran por transform. A eso se sumaban RPC que usaban estado local (`personajeActual`, `IsBlocking`) y RPC que reenviaban RPC. Resultado: cada cliente tenía su propia versión de la partida.

## Errores encontrados

### Photon / red
1. **Jugadas locales**: Sacar, Devolver, Armar, Rematar y Mover corrían solo en quien hacía clic; el otro veía algo solo si había PhotonTransformView, que pelea con el movimiento local (ownership).
2. **Azar sin sincronizar**: `Random.Range` (aterrizaje y probabilidad de bloqueo) se tiraba en un solo cliente y nadie más conocía el resultado.
3. **RPC que usan `personajeActual`** (`Bloquear`, `ActualizarEstadoBola`, `Pasar`): en el cliente remoto `personajeActual` es otro personaje o `null` → animación/flip en el personaje equivocado o `NullReferenceException`.
4. **Bloqueo siempre válido**: `personajeBloqueando` se asignaba con `personajeActual`, que en el cliente del rematador es el propio rematador. Se comparaba el rematador contra sí mismo y la comprobación de "misma fila" siempre daba verdadero.
5. **RPC en cadena**: `RecibirPelotaRPC` (All) llamaba a `RecogerPelotaRPC` (All) → cada cliente ejecutaba la recepción 2 veces. `PuntoRPC` (All) llamaba a `InstanciarPersonajesEnPosicionesIniciales` (All) → 4 ejecuciones y el pitido sonaba repetido.
6. **El punto se decidía con `ball.transform.position` en cada cliente** en el momento en que llegaba el RPC: con la pelota interpolada o con retraso, cada cliente podía decidir distinto.
7. **Sin validación de turno ni de equipo**: solo se ocultaban botones en `ClickHandler`. Cualquiera podía mandar acciones del otro equipo.
8. **Carrera al cargar la escena**: `AplicarSprites` mandaba RPC en `Start`, antes de saber si el otro cliente había cargado. Además `CustomProperties["playerAvatar"]` lanza excepción si falta la clave.
9. **`photonAnimatorView` nunca se asignaba** → `NullReferenceException` capturado y logueado por cada parámetro del animator (y además los registraba como Trigger aunque fueran bool/int). Las animaciones ya se sincronizan solas porque ahora todos ejecutan la misma jugada.
10. **`IsDoingAction` por cliente**: un `MovimientoPersonaje` en paralelo ponía `IsDoingAction = false` en medio de un saque.
11. **Sin manejo de desconexión**: si el rival se iba, la partida quedaba colgada.

### Lógica del juego
12. **Punto con `x == 1` exacto** no entraba en ninguna rama (`> 1` / `< 1`) → la partida se quedaba trabada.
13. **Bloqueo de pelota "alta"**: `Punto()` evaluaba la posición de la pelota en el holder (`y > 2`), que cuenta como "fuera" → el punto iba al atacante aunque lo bloquearan. Ahora un bloqueo siempre da el punto al equipo que defiende.
14. **Pase**: el armador se elegía por `ball.x > 1`; ahora por el equipo de quien pasa.
15. **`estadoActual` nunca se actualizaba** → `SumarTurnoDisplay` se llamaba en cada acción tras el primer cambio de estado. Ahora solo cuando cambia el estado (cambio de comportamiento: revisalo si el contador tenía otra intención).
16. **Seleccionar otro personaje en modo mover** dejaba las casillas del anterior y permitía mover al nuevo fuera de alcance.
17. **`Random.Range(0, 0)`** si `GetReachableTiles` devolvía lista vacía → excepción. Ahora cae en la casilla elegida.
18. **Selección de casilla con `RoundToInt` sobre el mouse**: las casillas ocupan `[x, x+1)`, así que clicar la mitad derecha elegía la casilla vecina. Ahora `FloorToInt`.
19. **Estado de recepción** dependía de la posición de la pelota ya movida por el offset local `(±7, 12, 0)`; ahora de la posición de aterrizaje.
20. **Bloqueo persistente**: `IsBlocking` seguía activo tras cambiar la posesión. Ahora se resetea al recibir y al marcar punto.
21. **`Time.timeScale`** podía quedar en 0.4 si algo interrumpía la jugada; se restaura tras cada comando.
22. **`IsTileAccessible`** reconstruía una `List` de ~60 elementos por cada vecino del BFS → ahora `HashSet` estático.
23. `Debug.LogError` usado como log normal (pausa el editor con "Error Pause" y ensucia la consola).
24. `ClickHandler`: ~600 líneas de `switch` duplicadas; reemplazado por `gameManager.AccionPermitida()`.

## Qué cambió en la arquitectura

`Botón → SolicitarAccion (RPC al master) → el master valida y tira los dados → EjecutarAccion (RPC AllViaServer) → cola de comandos → todos ejecutan lo mismo`.

- Un único `PhotonView` (el de `gameManager`). **Quitá PhotonTransformView y PhotonAnimatorView** de la pelota y de los personajes.
- Los RPC llevan índices de personaje (0-9), no ViewIDs.
- Avatares: se leen de `playerAvatar` de cada jugador (master = equipo izquierdo); ya no hay RPC.
- Handshake: el master no acepta acciones hasta que ambos clientes avisan que cargaron.
- Si el rival sale de la sala, se vuelve al lobby.
- Clic derecho cancela la selección de casilla.

## Pendiente / decisiones tuyas

- **Fin de partido** (6 puntos): sigue en `marcadorScript`; el juego no bloquea acciones tras el ganador.
- **Reconexión / late join**: no hay snapshot del estado. Habría que guardar estado y marcador en las propiedades de la sala.
- `GetReachableTiles` **no incluye la casilla clickeada**, así que la pelota nunca cae exactamente donde apuntás. Lo dejé igual; decidí no tocar el balance.
- `MovimientoPersonaje` suma +0.5 en Y al inicio y resta 0.5 al final; lo dejé igual, pero produce un salto visual al empezar.
- Campos eliminados de `gameManager` (no se usaban): `jugadorPrefab1/2`, `jugadorPruebaPrefab`, `_animator`, `photonAnimatorView`, `botones` sigue.

## Sin probar

No pude compilar ni ejecutar en Unity; solo verifiqué la sintaxis. Para probar sin lobby podés marcar `modoPruebaOffline` en el inspector (controla los dos equipos).
