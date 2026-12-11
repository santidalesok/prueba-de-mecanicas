# Prueba de mecanicas

Prototipo de **voleibol playa multijugador para dos jugadores**, desarrollado en Unity con **Photon Unity Networking 2 (PUN)**.

El jugador puede crear o unirse a una sala, elegir su personaje, mover jugadores por una cuadrícula y ejecutar saque, recepción, pase, armado, remate y bloqueo. Las acciones, las posiciones, los puntos y los efectos se sincronizan entre ambos clientes.

## Contenido

- [Características](#características)
- [Requisitos](#requisitos)
- [Configuración](#configuración)
- [Cómo ejecutar el proyecto](#cómo-ejecutar-el-proyecto)
- [Cómo jugar](#cómo-jugar)
- [Arquitectura](#arquitectura)
- [Código principal](#código-principal)
- [Escenas](#escenas)
- [Estructura de Assets](#estructura-de-assets)
- [Notas técnicas](#notas-técnicas)
- [Estado del proyecto](#estado-del-proyecto)

## Características

- Lobby multijugador para dos jugadores.
- Creación y unión a salas mediante Photon PUN.
- Selección de personajes y avatares.
- Equipos izquierdo y derecho con cinco personajes cada uno.
- Movimiento por casillas dentro de un alcance limitado.
- Saque, devolución, pase, armado, remate y bloqueo.
- Trayectorias curvas de la pelota.
- Cálculo de recepción según la distancia entre cada personaje y la pelota.
- Marcador y detección del ganador a seis puntos.
- Sincronización de acciones, marcadores, turnos y efectos mediante RPC.
- Animaciones específicas por personaje.
- Música persistente, efectos de sonido y control de silencio.
- Animaciones de puntos e interfaz mediante LeanTween.

## Requisitos

- Unity **2020.3.48f1**.
- Conexión a internet para usar Photon Cloud.
- Una aplicación configurada en **Photon Realtime** para las pruebas multijugador.

El proyecto ya incluye el SDK de Photon y LeanTween dentro de `Assets`.

## Configuración

1. Abre el proyecto con Unity 2020.3.48f1.
2. Espera a que Unity importe los paquetes y recursos.
3. En Unity, abre **Window > Photon Unity Networking > PUN Wizard**.
4. Usa el App ID de una aplicación Photon Realtime propia.
5. Abre la escena `Assets/Scenes/Menu.unity`.

Para probar el modo multijugador, ejecuta dos instancias del juego o dos compilaciones y conéctalas a la misma región y sala.

> Cada cliente debe utilizar el mismo App ID, App Version y configuración de red de Photon.

## Cómo ejecutar el proyecto

1. Abre el proyecto en Unity.
2. Carga `Assets/Scenes/Menu.unity`.
3. Pulsa **Play** en el editor.
4. Introduce un nombre de jugador.
5. Conéctate al lobby.
6. Crea una sala o únete a una existente.
7. Espera a que el anfitrión tenga dos jugadores.
8. Selecciona el personaje o avatar desde las flechas del lobby.
9. El anfitrión inicia la partida con el botón de jugar.

Al iniciar el juego, la escena `Juego` se carga automáticamente en todos los clientes gracias a `AutomaticallySyncScene` y `PhotonNetwork.LoadLevel`.

## Cómo jugar

El juego utiliza principalmente el ratón:

1. Haz clic sobre un personaje para seleccionarlo.
2. Si el personaje no tiene la pelota, pulsa **Mover** y selecciona una casilla azul.
3. Si el personaje tiene la pelota, aparecerán acciones disponibles según el estado de la jugada:
   - **Sacar**: inicia el saque y permite elegir el campo contrario.
   - **Devolver**: devuelve la pelota al otro lado.
   - **Pasar**: envía la pelota hacia un armador.
   - **Armar**: prepara una ubicación de ataque.
   - **Rematar**: golpea la pelota hacia el lado contrario.
   - **Bloquear**: activa la animación de bloqueo antes del remate rival.
4. La pelota termina en una casilla del campo.
5. Si un personaje puede alcanzarla, la recibe y continúa la jugada.
6. Si ningún personaje alcanza la pelota dentro del campo válido, se concede el punto.
7. Cuando un equipo alcanza seis puntos, el marcador muestra el ganador.

La cuadrícula y los límites de red impiden mover personajes o lanzar la pelota a zonas no válidas.

## Arquitectura

La partida se organiza alrededor de `gameManager`, que mantiene el estado global de la jugada y coordina personajes, pelota, casillas y acciones.

### Flujo general

```text
Menu
  -> InicioMultijugador
  -> Conectarse a Photon
  -> LobbyMultijugador
  -> Crear o unir una sala
  -> Seleccionar personaje
  -> Cargar la escena Juego
  -> Sincronizar acciones mediante RPC
  -> Actualizar marcador y reiniciar el saque
```

### Estado de la partida

`gameManager` utiliza el enum `estado` para representar la situación actual:

- `SaqueP1`: el jugador 1 debe sacar.
- `SaqueP2`: el jugador 2 debe sacar.
- `AtaqueP1DefensaP2`: el jugador 1 está atacando y el jugador 2 defendiendo.
- `AtaqueP2DefensaP1`: el jugador 2 está atacando y el jugador 1 defendiendo.

Las acciones usan corrutinas de Unity para desplazar la pelota y los personajes durante una cantidad determinada de tiempo.

## Código principal

| Archivo | Responsabilidad |
|---|---|
| `Assets/Scripts/gameManager.cs` | Controlador principal. Casillas, personajes, pelota, estados, movimientos, saque, pase, remate, bloqueo y puntos. |
| `Assets/Scripts/ConectarseScript.cs` | Nombre del usuario y conexión inicial a Photon. |
| `Assets/Scripts/LobbyManager.cs` | Lobby, creación de salas, lista de salas y lista de jugadores. |
| `Assets/Scripts/PlayerItem.cs` | Avatar y propiedades personalizadas de cada jugador. |
| `Assets/Scripts/RoomItem.cs` | Representación de una sala disponible en la interfaz. |
| `Assets/Scripts/ClickHandler.cs` | Detecta el clic sobre cada personaje. |
| `Assets/Scripts/PersonajeScript.cs` | Conversión entre posición del mundo y posición de cuadrícula. |
| `Assets/marcadorScript.cs` | Puntos, visual del marcador y equipo ganador. |
| `Assets/Scripts/DisplayPuntosScript.cs` | Contador de turnos sincronizado. |
| `Assets/Scripts/CasillaIluminada.cs` | Informa al `gameManager` cuando se selecciona una casilla. |
| `Assets/Scripts/audioManager.cs` | Singleton persistente para controlar la música. |
| `Assets/Scripts/photonPlayerSFX.cs` | Sincronización de remates, piques y pitidos. |
| `Assets/muteButton.cs` | Silenciar y restaurar la música. |
| `Assets/Scripts/leantweenScript.cs` | Animación visual de los textos de punto. |
| `Assets/Scripts/menuManager.cs` | Navegación del menú y créditos. |

## Sincronización de Photon

El proyecto usa estas herramientas principales de PUN:

- `PhotonNetwork.ConnectUsingSettings()`: conecta con la nube.
- `PhotonNetwork.CreateRoom()` y `JoinRoom()`: crea o une salas.
- `PhotonNetwork.LoadLevel()`: carga una escena sincronizada.
- `PhotonNetwork.SetPlayerCustomProperties()`: guarda el avatar seleccionado.
- `PhotonView.RPC()` y `[PunRPC]`: ejecutan lógica en todos los clientes.
- `RpcTarget.All`: hace que una RPC se ejecute tanto local como remotamente.
- `View.IsMine`: limita el control local a los objetos propiedad del cliente.
- `PhotonAnimatorView`: sincroniza parámetros de animación.

Las acciones compartidas incluyen mover personajes, cambiar el estado de la pelota, recibirla, contar puntos, cambiar posiciones iniciales y reproducir sonidos.

## Mecánicas internas

### Movimiento

- Las casillas se crean dentro de un rango rectangular.
- `GetReachableTiles` usa un recorrido por anchura.
- `IsTileAccessible` excluye zonas no válidas.
- `MovimientoPersonaje` mueve el personaje con interpolación suave.
- Solo puede hacerse una acción principal a la vez mediante `IsDoingAction`.

### Pelota

- La pelota se puede convertir en hija de un personaje para seguir su posición.
- Las acciones la separan del personaje con `transform.SetParent(null)`.
- Los lanzamientos usan `Vector3.Lerp` y una componente vertical basada en `Mathf.Sin`.
- Remates y acciones avanzadas también modifican la rotación de la pelota.

### Recepción

Para recibir la pelota:

1. Se calcula la posición de cada personaje en la cuadrícula.
2. Se mide la distancia hasta la casilla objetivo.
3. Si está dentro de `ballPickupRange`, se considera candidato.
4. Se elige al personaje que tenga menor distancia.
5. Se sincroniza la recepción mediante `RecibirPelotaRPC`.

### Puntos

`Punto()` calcula si la pelota terminó dentro o fuera del campo y suma el punto al equipo correspondiente.

`PuntoRPC()`:

- Muestra el texto del punto.
- Cambia el estado al saque del equipo adecuado.
- Coloca la pelota junto al sacador.
- Restablece las posiciones iniciales con una RPC.

## Escenas

| Escena | Uso |
|---|---|
| `Menu.unity` | Menú principal y créditos. |
| `InicioMultijugador.unity` | Nombre del jugador y conexión a Photon. |
| `LobbyMultijugador.unity` | Salas y selección de personaje. |
| `Juego.unity` | Partida principal. |
| `PruebasPun.unity` | Pruebas anteriores de PUN. |

## Estructura de Assets

```text
Assets/
├── Animations/       Animadores y animaciones de personajes y entorno
├── Audio/            Música y efectos de sonido
├── LeanTween/        Biblioteca de animaciones por código
├── Photon/           SDK y demos de Photon PUN 2
├── Prefabs/          Prefabs auxiliares del proyecto
├── Resources/        Prefabs disponibles para instanciación mediante Photon
├── Scenes/           Escenas del juego y de pruebas
├── Scripts/          Scripts propios, lobby y prototipos
├── Sprites/          Personajes, entorno y interfaz
└── Tiles/            Recursos gráficos de tablero y mapa
```

## Notas técnicas

- El proyecto está preparado para Unity **2020.3.48f1**.
- El SDK incluido utiliza **Photon PUN 2**.
- La red está limitada a una partida de dos jugadores por sala.
- El anfitrión puede iniciar la partida cuando hay al menos dos jugadores.
- Los avatares se sincronizan mediante una propiedad personalizada llamada `playerAvatar`.
- El juego usa RPC para efectos visuales y sonoros compartidos.
- El repositorio contiene scripts y escenas heredadas de pruebas anteriores de PUN.
- `Pun2Manager.cs`, `PUN2ContadorScript.cs` y `PUN2FalsoJugadorScript.cs` son prototipos auxiliares y no forman parte principal del flujo terminado.
- Algunas referencias y funciones ya no utilizadas están comentadas dentro de `gameManager.cs`.

## Estado del proyecto

Esta versión corresponde a un **prototipo funcional de mecánicas y multijugador local en red**. Los elementos principales están implementados, pero el repositorio puede requerir ajustes adicionales para mejorar:

- Validación de final de partido.
- Gestión de desconexiones y reconexiones.
- Autoridad de servidor y prevención de acciones inválidas.
- Interfaz adaptable a distintas resoluciones.
- Organización y eliminación de código heredado.
- Pruebas automatizadas.
