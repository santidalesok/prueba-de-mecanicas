using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using Photon.Pun;
using Photon.Realtime;

public enum estado
{
    SaqueP1,
    SaqueP2,
    AtaqueP1DefensaP2,
    AtaqueP2DefensaP1,
}

[System.Serializable]
public class CanchaConfig
{
    public string nombre;
    [Tooltip("Objetos que se muestran con esta cancha. NO incluir el objeto que tiene marcadorScript ni DisplayPuntosScript.")]
    public GameObject[] objetos;
    public bool usarColorFondo;
    public Color colorFondo = Color.black;
}

/// <summary>
/// MODELO DE RED (resumen):
///  1. El jugador local solo PIDE una acción  -> SolicitarAccion (RPC al master).
///  2. El master la valida, tira los dados (aterrizaje, bloqueo) y decide el receptor
///     -> EjecutarAccion (RPC AllViaServer, mismo orden para todos).
///  3. TODOS los clientes (incluido el que pidió) meten el comando en una cola y lo
///     ejecutan igual, con los mismos datos. Nada de PhotonTransformView ni PhotonAnimatorView.
///  Equipo 1 (izquierda, personajes 0-4) = master. Equipo 2 (derecha, 5-9) = el otro jugador.
/// </summary>
public class gameManager : MonoBehaviourPunCallbacks
{
    public estado estado;
    private estado estadoActual;

    [Space(25)]
    [Header("Scripts")]
    DisplayPuntosScript displayPuntosScript;
    public leantweenScript LeantweenScript;
    marcadorScript marcadorScript;
    public photonPlayerSFX sfxScript;

    [Tooltip("true = marcadorScript, DisplayPuntosScript y photonPlayerSFX ya sincronizan por su cuenta (RPC interno): " +
             "solo el master los llama. false = son locales: los llama cada cliente.")]
    public bool scriptsExternosSincronizados = true;

    [Space(25)]
    [Header("Personajes")]
    public GameObject[] personajes;
    [HideInInspector] public GameObject personajeActual;
    [HideInInspector] public GameObject personajeBloqueando;

    [Header("Objetos")]
    public GameObject ball;
    [Tooltip("YSort de la pelota (opcional). Hace que, al volar, se ordene por su sombra en el suelo y no por su altura.")]
    public YSort ballSort;
    public GameObject casillaIluminadaPrefab;
    public GameObject ballHolderAlto;
    public GameObject ballHolderBajo;
    public GameObject textHolder;
    public GameObject textHolderPopUpLeft;
    public GameObject textHolderPopUpRight;
    public float ballPickupRange = 2.5f;
    [HideInInspector] public bool IsBlocking = false;

    [Header("Botones")]
    public GameObject[] botones;
    public Button botonMoverPersonaje;
    public Button botonSacar;
    public Button botonDevolver;
    public Button botonPasar;
    public Button botonArmar;
    public Button botonRematar;
    public Button botonBloquear;

    [Header("Textos")]
    public GameObject textoPointP1;
    public GameObject textoPointP2;
    public GameObject textoSpike;

    [Header("Animator")]
    public Animator animator;

    [Header("Skins")]
    public Sprite[] playerSkins;
    public RuntimeAnimatorController[] animators;

    [Header("Red / escenas")]
    public string escenaLobby = "LobbyMultijugador";
    public string escenaMenu = "Menu";

    [Header("Canchas")]
    [Tooltip("Todas las canchas. Al empezar se apagan los objetos de TODAS y se encienden solo los de la elegida en el lobby.")]
    public CanchaConfig[] canchas;

    [Header("Pruebas")]
    [Tooltip("Cancha que se usa en modoPruebaOffline (índice de la lista 'Canchas').")]
    public int canchaPrueba = 0;
    [Tooltip("Permite abrir la escena Juego sola, sin lobby, y controlar los dos equipos. (No probado)")]
    public bool modoPruebaOffline = false;

    // ------------------------------------------------------------------ estado interno
    enum Accion { Mover = 0, Sacar = 1, Devolver = 2, Pasar = 3, Armar = 4, Rematar = 5, Bloquear = 6 }
    enum Pendiente { Ninguna, Mover, Sacar, Devolver, Armar, Rematar }

    struct Comando
    {
        public Accion accion;
        public int idx, tx, ty, receptor;
        public bool bloqueado;
    }

    public bool IsDoingAction { get; private set; }
    public bool partidaIniciada { get; private set; }

    Pendiente pendiente = Pendiente.Ninguna;
    int indiceActual = -1;
    int bloqueadorIdx = -1;
    int maxMovementRange = 2;
    float bloqueoSolicitudHasta = 0f;

    bool soyP1;
    int actorP1;
    bool controlTotal;

    readonly Queue<Comando> cola = new Queue<Comando>();
    readonly HashSet<int> listos = new HashSet<int>();                 // solo lo usa el master
    readonly Dictionary<Vector2Int, GameObject> casillasPorPosicion = new Dictionary<Vector2Int, GameObject>();

    static readonly Vector3 OffsetBolaIzq = new Vector3(7, 12, 0);
    static readonly Vector3 OffsetBolaDer = new Vector3(-7, 12, 0);

    readonly Vector2Int[] posicionesInicialesSaque1 =
    {
        new Vector2Int(-18, -6), new Vector2Int(-11, -1), new Vector2Int(-5, -6), new Vector2Int(-5, -1), new Vector2Int(-2, -3),
        new Vector2Int(12, -1),  new Vector2Int(13, -5),  new Vector2Int(8, -6),  new Vector2Int(5, -1),  new Vector2Int(3, -4)
    };
    readonly Vector2Int[] posicionesInicialesSaque2 =
    {
        new Vector2Int(-12, -6), new Vector2Int(-11, -1), new Vector2Int(-5, -6), new Vector2Int(-5, -1), new Vector2Int(-2, -3),
        new Vector2Int(17, -1),  new Vector2Int(13, -5),  new Vector2Int(8, -6),  new Vector2Int(5, -1),  new Vector2Int(3, -4)
    };

    // Casillas no accesibles (red, límites). Antes se reconstruía una List en cada llamada del BFS.
    static readonly HashSet<Vector2Int> casillasBloqueadas = CrearCasillasBloqueadas();

    static HashSet<Vector2Int> CrearCasillasBloqueadas()
    {
        var h = new HashSet<Vector2Int>
        {
            // red
            new Vector2Int(1, -5), new Vector2Int(1, -7), new Vector2Int(1, -6), new Vector2Int(1, -4),
            new Vector2Int(0, -3), new Vector2Int(0, -2), new Vector2Int(0, -1), new Vector2Int(-1, -1),
            new Vector2Int(-1, 0), new Vector2Int(-1, 1), new Vector2Int(-1, 2), new Vector2Int(-2, 2),
            // límite izquierdo
            new Vector2Int(-17, -7), new Vector2Int(-17, -6), new Vector2Int(-17, -5), new Vector2Int(-16, -4),
            new Vector2Int(-16, -3), new Vector2Int(-15, -2), new Vector2Int(-15, -1), new Vector2Int(-15, 0),
            new Vector2Int(-14, 1),
            // límite derecho
            new Vector2Int(19, -7), new Vector2Int(19, -6), new Vector2Int(18, -5), new Vector2Int(17, -4),
            new Vector2Int(16, -3), new Vector2Int(16, -2), new Vector2Int(15, -1), new Vector2Int(14, 0),
            new Vector2Int(13, 1),
        };
        // límite superior
        for (int x = -15; x <= 13; x++) h.Add(new Vector2Int(x, 1));
        return h;
    }

    // ------------------------------------------------------------------ ciclo de vida
    void Awake()
    {
        if (modoPruebaOffline && !PhotonNetwork.IsConnected)
        {
            PhotonNetwork.OfflineMode = true;
            PhotonNetwork.CreateRoom("offline");
            controlTotal = true;
        }
    }

    void Start()
    {
        estado = estado.SaqueP1;
        estadoActual = estado;
        IsDoingAction = false;

        displayPuntosScript = FindObjectOfType<DisplayPuntosScript>();
        marcadorScript = FindObjectOfType<marcadorScript>();

        ApagarCanchas();

        InstanciarCasillas();
        DesactivarCasillasIluminadas();
        DeactivateAllButtons();
        ColocarPersonajesIniciales();

        StartCoroutine(ProcesarCola());
        StartCoroutine(Iniciar());
    }

    IEnumerator Iniciar()
    {
        float espera = 0f;
        while (!PhotonNetwork.InRoom)
        {
            espera += Time.unscaledDeltaTime;
            if (espera > 3f)
            {
                Debug.LogWarning("gameManager: no hay sala de Photon. Entrá desde el lobby o activá 'modoPruebaOffline'.");
                espera = -9999f;
            }
            yield return null;
        }

        soyP1 = PhotonNetwork.IsMasterClient;
        actorP1 = PhotonNetwork.MasterClient.ActorNumber;
        AplicarSprites();
        AplicarCancha(LeerCancha());

        // Aviso al master de que mi escena ya cargó; cuando estén todos, el master da la salida.
        photonView.RPC(nameof(ClienteListo), RpcTarget.MasterClient);
    }

    [PunRPC]
    void ClienteListo(PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient) return;
        listos.Add(info.Sender.ActorNumber);
        if (listos.Count >= PhotonNetwork.CurrentRoom.PlayerCount)
            photonView.RPC(nameof(ComenzarPartida), RpcTarget.AllViaServer);
    }

    [PunRPC]
    void ComenzarPartida()
    {
        partidaIniciada = true;
        ColocarPersonajesIniciales();
        SfxPitido();
    }

    void Update()
    {
        if (pendiente == Pendiente.Ninguna) return;

        if (Input.GetMouseButtonDown(1))            // clic derecho = cancelar
        {
            CancelarPendiente();
            ActualizarBotones();
            return;
        }

        if (!Input.GetMouseButtonDown(0)) return;
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
        if (!CasillaActivaBajoMouse(out Vector2Int tile)) return;

        Accion a;
        switch (pendiente)
        {
            case Pendiente.Mover: a = Accion.Mover; break;
            case Pendiente.Sacar: a = Accion.Sacar; break;
            case Pendiente.Devolver: a = Accion.Devolver; break;
            case Pendiente.Armar: a = Accion.Armar; break;
            default: a = Accion.Rematar; break;
        }
        int idx = indiceActual;
        CancelarPendiente();
        EnviarSolicitud(a, idx, tile.x, tile.y);
    }

    // ------------------------------------------------------------------ cancha elegida
    int LeerCancha()
    {
        if (controlTotal) return canchaPrueba;
        if (PhotonNetwork.CurrentRoom != null && PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue("cancha", out object v))
            return System.Convert.ToInt32(v);
        return 0;
    }

    void ApagarCanchas()
    {
        if (canchas == null) return;
        foreach (var c in canchas)
            if (c != null && c.objetos != null)
                foreach (var o in c.objetos)
                    if (o != null) o.SetActive(false);
    }

    void AplicarCancha(int indice)
    {
        if (canchas == null || canchas.Length == 0) return;
        if (indice < 0 || indice >= canchas.Length) indice = 0;

        ApagarCanchas();                                   // primero todas apagadas, así un objeto compartido entre canchas queda bien
        CanchaConfig c = canchas[indice];
        if (c.objetos != null)
            foreach (var o in c.objetos)
                if (o != null) o.SetActive(true);
        if (c.usarColorFondo && Camera.main != null) Camera.main.backgroundColor = c.colorFondo;
    }

    // ------------------------------------------------------------------ sprites / avatares
    void AplicarSprites()
    {
        Player p1 = PhotonNetwork.MasterClient;
        Player p2 = null;
        foreach (var p in PhotonNetwork.PlayerList)
            if (p != p1) p2 = p;

        int av1 = AvatarDe(p1);
        int av2 = p2 != null ? AvatarDe(p2) : av1;
        AplicarAvatar(0, 5, av1);
        AplicarAvatar(5, 10, av2);
    }

    int AvatarDe(Player p)
    {
        if (p != null && p.CustomProperties != null && p.CustomProperties.TryGetValue("playerAvatar", out object v))
            return System.Convert.ToInt32(v);
        return 0;
    }

    void AplicarAvatar(int desde, int hasta, int avatar)
    {
        for (int i = desde; i < hasta && i < personajes.Length; i++)
        {
            Transform t = personajes[i].transform.Find("Personaje");
            if (t == null) continue;

            Animator anim = t.GetComponent<Animator>();
            if (anim != null)
            {
                if (avatar < animators.Length) anim.runtimeAnimatorController = animators[avatar];
                anim.SetInteger("AvatarIndex", avatar);
            }
            SpriteRenderer sr = t.GetComponent<SpriteRenderer>();
            if (sr != null && avatar < playerSkins.Length) sr.sprite = playerSkins[avatar];
        }
    }

    // ------------------------------------------------------------------ selección y botones
    public void SeleccionarPersonaje(int indice)
    {
        if (!partidaIniciada || IsDoingAction) return;
        if (indice < 0 || indice >= personajes.Length) return;
        // Si estoy eligiendo casilla y el clic cae sobre una casilla activa, manda la casilla.
        if (pendiente != Pendiente.Ninguna && CasillaActivaBajoMouse(out _)) return;

        CancelarPendiente();
        if (personajeActual != null) MarcadorSeleccion(personajeActual, false);

        indiceActual = indice;
        personajeActual = personajes[indice];
        MarcadorSeleccion(personajeActual, true);
        animator = personajeActual.GetComponentInChildren<Animator>();
        ObtenerUbicacionDelPersonaje();
        ActualizarBotones();
    }

    void Deseleccionar()
    {
        CancelarPendiente();
        if (personajeActual != null) MarcadorSeleccion(personajeActual, false);
        personajeActual = null;
        indiceActual = -1;
        DeactivateAllButtons();
    }

    void MarcadorSeleccion(GameObject p, bool on)
    {
        if (p != null && p.transform.childCount > 1) p.transform.GetChild(1).gameObject.SetActive(on);
    }

    bool EsMio(int idx) => controlTotal || ((idx < 5) == soyP1);

    /// <summary>Única fuente de verdad de qué puede hacer cada personaje. La usan la UI y el master.</summary>
    bool AccionPermitida(int idx, Accion a)
    {
        if (idx < 0 || idx >= personajes.Length) return false;
        bool equipo1 = idx < 5;
        int rol = idx % 5;                       // 0 sacador, 2 bajo, 3 alto, 4 armador
        Transform padre = ball.transform.parent;
        bool tieneBola = padre == personajes[idx].transform;
        bool bolaAlta = padre == ballHolderAlto.transform;
        bool bolaBaja = padre == ballHolderBajo.transform;

        if (estado == estado.SaqueP1 || estado == estado.SaqueP2)
        {
            bool sacaEquipo1 = estado == estado.SaqueP1;
            if (equipo1 == sacaEquipo1) return a == Accion.Sacar && rol == 0;
            return a == Accion.Mover;
        }

        bool ataca1 = estado == estado.AtaqueP1DefensaP2;
        if (equipo1 != ataca1)                   // defiende
        {
            if (a == Accion.Mover) return true;
            if (a == Accion.Bloquear) return (rol == 2 || rol == 3) && !IsBlocking;
            return false;
        }

        switch (a)                               // ataca
        {
            case Accion.Devolver: return tieneBola;
            case Accion.Pasar: return tieneBola && rol != 4;
            case Accion.Armar: return tieneBola && rol == 4;
            case Accion.Rematar: return (rol == 3 && bolaAlta) || (rol == 2 && bolaBaja);
            default: return false;
        }
    }

    void ActualizarBotones()
    {
        DeactivateAllButtons();
        if (!partidaIniciada || IsDoingAction || pendiente != Pendiente.Ninguna) return;
        if (indiceActual < 0 || !EsMio(indiceActual)) return;

        SetBoton(botonMoverPersonaje, AccionPermitida(indiceActual, Accion.Mover));
        SetBoton(botonSacar, AccionPermitida(indiceActual, Accion.Sacar));
        SetBoton(botonDevolver, AccionPermitida(indiceActual, Accion.Devolver));
        SetBoton(botonPasar, AccionPermitida(indiceActual, Accion.Pasar));
        SetBoton(botonArmar, AccionPermitida(indiceActual, Accion.Armar));
        SetBoton(botonRematar, AccionPermitida(indiceActual, Accion.Rematar));
        SetBoton(botonBloquear, AccionPermitida(indiceActual, Accion.Bloquear));
    }

    void SetBoton(Button b, bool on)
    {
        if (b != null) b.gameObject.SetActive(on);
    }

    public void DeactivateAllButtons()
    {
        if (botones != null)
            foreach (var b in botones)
                if (b != null) b.SetActive(false);
        SetBoton(botonMoverPersonaje, false);
        SetBoton(botonSacar, false);
        SetBoton(botonDevolver, false);
        SetBoton(botonPasar, false);
        SetBoton(botonArmar, false);
        SetBoton(botonRematar, false);
        SetBoton(botonBloquear, false);
    }

    // Se conservan por compatibilidad con otros scripts.
    public void ActivarBotonMoverPersonaje() { SetBoton(botonMoverPersonaje, true); }
    public void ActivarBotonSacar() { SetBoton(botonSacar, true); }
    public void NoRematar() { SetBoton(botonRematar, false); }

    public void ObtenerUbicacionDelPersonaje() { }   // ya no hace falta: se calcula bajo demanda con GridDe()

    // ------------------------------------------------------------------ handlers de los botones (se mantienen los nombres)
    public void OnBotonMoverPersonajeClick() { IniciarSeleccion(Pendiente.Mover); }
    public void OnBotonSacarClick() { IniciarSeleccion(Pendiente.Sacar); }
    public void OnBotonDevolverClick() { IniciarSeleccion(Pendiente.Devolver); }
    public void OnBotonArmarClick() { IniciarSeleccion(Pendiente.Armar); }
    public void OnBotonRematarClick() { IniciarSeleccion(Pendiente.Rematar); }

    public void OnBotonPasarClick()
    {
        if (indiceActual < 0) return;
        DeactivateAllButtons();
        EnviarSolicitud(Accion.Pasar, indiceActual, 0, 0);
    }

    public void OnBotonBloquearClick()
    {
        if (indiceActual < 0) return;
        DeactivateAllButtons();
        EnviarSolicitud(Accion.Bloquear, indiceActual, 0, 0);
    }

    /// <summary>Compatibilidad: CasillaIluminada puede seguir llamando a esto con la posición de la casilla.</summary>
    public void MoverPersonajeA(Vector3 nuevaPosicion)
    {
        if (pendiente != Pendiente.Mover || indiceActual < 0) return;
        int idx = indiceActual;
        Vector2Int tile = new Vector2Int(Mathf.FloorToInt(nuevaPosicion.x), Mathf.FloorToInt(nuevaPosicion.y));
        CancelarPendiente();
        EnviarSolicitud(Accion.Mover, idx, tile.x, tile.y);
    }

    void IniciarSeleccion(Pendiente p)
    {
        if (!partidaIniciada || IsDoingAction || indiceActual < 0) return;
        DesactivarCasillasIluminadas();
        DeactivateAllButtons();
        pendiente = p;

        switch (p)
        {
            case Pendiente.Mover: MostrarCasillasAlcanzables(); break;
            case Pendiente.Armar: MostrarOpcionesDeArmar(); break;
            default: MostrarLadoContrario(); break;
        }
    }

    void CancelarPendiente()
    {
        if (pendiente == Pendiente.Ninguna) return;
        pendiente = Pendiente.Ninguna;
        DesactivarCasillasIluminadas();
    }

    // ------------------------------------------------------------------ red: pedir -> validar -> ejecutar
    void EnviarSolicitud(Accion a, int idx, int tx, int ty)
    {
        if (!partidaIniciada || !PhotonNetwork.InRoom) return;
        if (Time.unscaledTime < bloqueoSolicitudHasta) return;      // evita doble clic / doble solicitud
        bloqueoSolicitudHasta = Time.unscaledTime + 0.4f;
        photonView.RPC(nameof(SolicitarAccion), RpcTarget.MasterClient, (int)a, idx, tx, ty);
    }

    /// <summary>Solo corre en el master. Valida, resuelve el azar y reparte el resultado.</summary>
    [PunRPC]
    void SolicitarAccion(int accionInt, int idx, int tx, int ty, PhotonMessageInfo info)
    {
        if (!PhotonNetwork.IsMasterClient || !partidaIniciada) return;
        if (idx < 0 || idx >= personajes.Length) return;

        bool remitenteEsP1 = info.Sender != null && info.Sender.ActorNumber == actorP1;
        if (!controlTotal && ((idx < 5) != remitenteEsP1)) return;     // solo mueve su propio equipo
        if (IsDoingAction || cola.Count > 0) return;                    // hay una jugada en curso

        Accion a = (Accion)accionInt;
        if (!AccionPermitida(idx, a)) return;

        Vector2Int click = new Vector2Int(tx, ty);
        int receptor = -1;
        bool bloqueado = false;
        int destX = tx, destY = ty;

        switch (a)
        {
            case Accion.Mover:
                if (!GetReachableTiles(GridDe(idx), maxMovementRange).Contains(click)) return;
                if (!casillasPorPosicion.ContainsKey(click)) return;
                break;

            case Accion.Sacar:
            case Accion.Devolver:
            case Accion.Rematar:
                if (!casillasPorPosicion.ContainsKey(click) || !LadoContrarioValido(idx, tx)) return;
                Vector2Int aterrizaje = ElegirAterrizaje(click, a == Accion.Rematar ? 2 : 3);
                destX = aterrizaje.x;
                destY = aterrizaje.y;
                if (a == Accion.Rematar) bloqueado = ResolverBloqueo(idx);
                receptor = bloqueado ? -1 : BuscarReceptor(aterrizaje);
                break;

            case Accion.Armar:
                if (!OpcionesDeArmar(idx).Contains(click)) return;
                break;
        }

        photonView.RPC(nameof(EjecutarAccion), RpcTarget.AllViaServer, accionInt, idx, destX, destY, receptor, bloqueado);
    }

    [PunRPC]
    void EjecutarAccion(int accionInt, int idx, int tx, int ty, int receptor, bool bloqueado)
    {
        cola.Enqueue(new Comando
        {
            accion = (Accion)accionInt,
            idx = idx,
            tx = tx,
            ty = ty,
            receptor = receptor,
            bloqueado = bloqueado
        });
        IsDoingAction = true;
        CancelarPendiente();
        DeactivateAllButtons();
    }

    /// <summary>Un solo procesador por cliente: los comandos nunca se pisan y salen en el mismo orden en todos.</summary>
    IEnumerator ProcesarCola()
    {
        while (true)
        {
            if (cola.Count == 0)
            {
                yield return null;
                continue;
            }

            Comando c = cola.Dequeue();
            yield return Ejecutar(c);

            Time.timeScale = 1f;                        // red de seguridad tras hit-stop / cámara lenta
            IsDoingAction = cola.Count > 0;
            if (!IsDoingAction) ActualizarBotones();
        }
    }

    IEnumerator Ejecutar(Comando c)
    {
        DescongelarAnimaciones();
        DesactivarCasillasIluminadas();
        DeactivateAllButtons();

        switch (c.accion)
        {
            case Accion.Mover: yield return MoverCo(c); break;
            case Accion.Sacar: yield return SaqueCo(c); break;
            case Accion.Devolver: yield return DevolverCo(c); break;
            case Accion.Pasar: yield return PaseCo(c); break;
            case Accion.Armar: yield return ArmadoCo(c); break;
            case Accion.Rematar: yield return RemateCo(c); break;
            case Accion.Bloquear: BloquearAhora(c.idx); break;
        }
    }

    // ------------------------------------------------------------------ dados y reglas (solo master)
    Vector2Int ElegirAterrizaje(Vector2Int click, int radio)
    {
        List<Vector2Int> posibles = GetReachableTiles(click, radio);
        return posibles.Count > 0 ? posibles[Random.Range(0, posibles.Count)] : click;
    }

    bool ResolverBloqueo(int rematador)
    {
        if (!IsBlocking || bloqueadorIdx < 0) return false;
        if ((bloqueadorIdx < 5) == (rematador < 5)) return false;       // el bloqueador debe ser del equipo rival
        if (Random.Range(0f, 1f) <= 0.35f) return false;

        float yB = personajes[bloqueadorIdx].transform.position.y;
        float yR = personajes[rematador].transform.position.y;
        return (yB < -4 && yR < -4) || (yB > -4 && yR > -4);            // misma fila (alto/bajo)
    }

    int BuscarReceptor(Vector2Int tile)
    {
        int mejor = -1;
        float menor = float.MaxValue;
        for (int i = 0; i < personajes.Length; i++)
        {
            if (personajes[i] == null) continue;
            float d = CalcularDistancia(personajes[i], tile);
            if (d <= ballPickupRange && d < menor)
            {
                menor = d;
                mejor = i;
            }
        }
        return mejor;
    }

    bool LadoContrarioValido(int idx, int tx)
    {
        float x = personajes[idx].transform.position.x;
        return x <= 1 ? tx > 1 : tx < 1;
    }

    /// <summary>true si el punto es para el equipo 1 (izquierda), según dónde cayó la pelota.</summary>
    bool GanaP1(Vector3 pos)
    {
        if (pos.x >= 1)
        {
            bool dentro = pos.x < 18 && pos.y < 1 && pos.y > -8;
            return dentro;               // cayó dentro del campo derecho -> punto de la izquierda
        }
        else
        {
            bool dentro = pos.x > -16 && pos.y < 1 && pos.y > -8;
            return !dentro;              // cayó dentro del campo izquierdo -> punto de la derecha
        }
    }

    // ------------------------------------------------------------------ jugadas (corren igual en TODOS los clientes)
    IEnumerator MoverCo(Comando c)
    {
        GameObject p = personajes[c.idx];
        yield return MovimientoPersonaje(p.transform.position, new Vector3(c.tx + 0.5f, c.ty + 0.5f, 0), p);
    }

    IEnumerator SaqueCo(Comando c)
    {
        GameObject sacador = personajes[c.idx];
        ball.transform.SetParent(null);
        float correccion = sacador.transform.position.x < 0 ? -1.2f : 1.2f;
        Vector3 inicio = ball.transform.position;

        yield return new WaitForSeconds(0.1f);

        if (c.idx == 5)
            StartCoroutine(MovimientoPersonaje(personajes[5].transform.position, new Vector3(12.5f, -0.5f, 0), personajes[5]));
        else if (c.idx == 0)
            StartCoroutine(MovimientoPersonaje(personajes[0].transform.position, new Vector3(-12.5f, -6.5f, 0), personajes[0]));

        MandarReceptor(c);
        SfxRemate();

        Vector3 fin = DestinoPelota(c, correccion);
        yield return VolarPelota(new Vector3(inicio.x, inicio.y + 0.5f, inicio.z), fin, 1.5f, 2.5f);

        ResolverFinal(c, fin);
        yield return new WaitForSeconds(1.2f);
    }

    IEnumerator DevolverCo(Comando c)
    {
        GameObject jugador = personajes[c.idx];
        ball.transform.SetParent(null);
        float correccion = jugador.transform.position.x < 0 ? -1.2f : 1.2f;
        Vector3 inicio = ball.transform.position;

        MandarReceptor(c);

        Vector3 fin = DestinoPelota(c, correccion);
        yield return VolarPelota(new Vector3(inicio.x, inicio.y + 0.5f, inicio.z), fin, 1.5f, 2.5f);

        ResolverFinal(c, fin);
        SetTrigger(c.idx, "endreceive");
        SetBool(c.idx, "receive", false);
    }

    IEnumerator PaseCo(Comando c)
    {
        bool equipo1 = c.idx < 5;
        int armador = equipo1 ? 4 : 9;
        float corr = equipo1 ? -2f : 2f;
        Vector3 holderLocal = equipo1 ? new Vector3(-8, 15, 0) : new Vector3(8, 15, 0);
        GameObject arm = personajes[armador];

        ball.transform.SetParent(null);
        Vector3 inicio = ball.transform.position;

        SpriteRenderer sr = arm.GetComponentInChildren<SpriteRenderer>();
        if (sr != null) sr.flipX = !sr.flipX;
        SetTrigger(c.idx, "endreceive");
        SetBool(c.idx, "receive", false);

        Vector3 fin = new Vector3(arm.transform.position.x + corr, arm.transform.position.y + 3, arm.transform.position.z);
        yield return VolarPelota(inicio, fin, 1.5f, 2.5f);

        ball.transform.SetParent(arm.transform);
        ball.transform.localPosition = holderLocal;
    }

    IEnumerator ArmadoCo(Comando c)
    {
        ball.transform.SetParent(null);
        Vector3 inicio = ball.transform.position;
        SetTrigger(c.idx, "Pass");

        Vector3 fin = new Vector3(c.tx, c.ty, 0);
        yield return VolarPelota(inicio, fin, 1.0f, 1.5f);

        SpriteRenderer sr = personajes[c.idx].GetComponentInChildren<SpriteRenderer>();
        if (sr != null) sr.flipX = !sr.flipX;

        Transform holder;
        if (fin.y > 2) holder = ballHolderAlto.transform;
        else if (fin.y < -2) holder = ballHolderBajo.transform;
        else holder = (Vector3.Distance(fin, ballHolderAlto.transform.position) <= Vector3.Distance(fin, ballHolderBajo.transform.position))
                        ? ballHolderAlto.transform : ballHolderBajo.transform;
        ball.transform.SetParent(holder);
    }

    IEnumerator RemateCo(Comando c)
    {
        GameObject rematador = personajes[c.idx];
        ball.transform.SetParent(null);
        Vector3 inicio = ball.transform.position;

        if (c.bloqueado)
        {
            yield return BloqueadoCo(c, inicio);
            yield break;
        }

        ResetBloqueo();
        float correccion = rematador.transform.position.x < 0 ? -1.2f : 1.2f;
        Vector3 fin = DestinoPelota(c, correccion);

        MandarReceptor(c);
        SetTrigger(c.idx, "Spike");
        yield return new WaitForSeconds(0.7f);
        yield return HitStop(0.12f);
        SfxRemate();
        if (LeantweenScript != null) LeantweenScript.AparecerTextoPunto(textoSpike, textHolderPopUpLeft);

        yield return VolarPelota(new Vector3(inicio.x, inicio.y + 0.5f, inicio.z), fin, 1.0f, 0f, true);
        ResolverFinal(c, fin);
    }

    IEnumerator BloqueadoCo(Comando c, Vector3 inicio)
    {
        // el bloqueador visual es el del equipo rival, en la fila de la pelota
        int bloqueador = c.idx < 5 ? (inicio.y < -1 ? 7 : 8) : (inicio.y < -1 ? 2 : 3);
        Vector3 medio = new Vector3(personajes[bloqueador].transform.position.x, inicio.y + 2.0f, inicio.z);

        SetTrigger(c.idx, "Spike");
        yield return new WaitForSeconds(0.7f);
        yield return HitStop(0.12f);
        Time.timeScale = 0.4f;

        yield return VolarPelota(inicio, medio, 0.25f, 0f);
        yield return VolarPelota(medio, inicio, 0.25f, 0f);

        ResetBloqueo();
        AplicarPunto(c.idx >= 5);            // un bloqueo siempre da el punto al equipo que defiende
        ActualizarTurno();
    }

    void BloquearAhora(int idx)
    {
        IsBlocking = true;
        bloqueadorIdx = idx;
        personajeBloqueando = personajes[idx];
        SetBool(idx, "Block", true);
    }

    void ResetBloqueo()
    {
        IsBlocking = false;
        bloqueadorIdx = -1;
        personajeBloqueando = null;
        for (int i = 0; i < personajes.Length; i++) SetBool(i, "Block", false);
    }

    // ------------------------------------------------------------------ resultado de una jugada
    Vector3 DestinoPelota(Comando c, float correccion)
    {
        return c.receptor >= 0
            ? new Vector3(c.tx + correccion, c.ty + 1.8f, 0)
            : new Vector3(c.tx, c.ty + 0.5f, 0);
    }

    void MandarReceptor(Comando c)
    {
        if (c.receptor < 0) return;
        GameObject r = personajes[c.receptor];
        StartCoroutine(MovimientoPersonaje(r.transform.position, new Vector3(c.tx, c.ty, 0), r));
    }

    void ResolverFinal(Comando c, Vector3 posFinal)
    {
        ball.transform.position = posFinal;
        if (c.receptor >= 0) RecogerPelota(c.receptor, posFinal);
        else AplicarPunto(GanaP1(posFinal));
        ActualizarTurno();
    }

    void RecogerPelota(int idx, Vector3 posAterrizaje)
    {
        GameObject p = personajes[idx];
        SetBool(idx, "receive", true);
        animator = p.GetComponentInChildren<Animator>();

        ball.transform.SetParent(p.transform);
        ball.transform.localPosition = Mathf.RoundToInt(posAterrizaje.x) < 1 ? OffsetBolaIzq : OffsetBolaDer;
        estado = posAterrizaje.x < 1 ? estado.AtaqueP1DefensaP2 : estado.AtaqueP2DefensaP1;
        ResetBloqueo();
    }

    void AplicarPunto(bool ganaP1)
    {
        ResetBloqueo();

        if (LlamaScriptsExternos() && marcadorScript != null)
        {
            if (ganaP1) marcadorScript.SumarPuntosLeft();
            else marcadorScript.SumarMarcadorRight();
        }

        if (LeantweenScript != null)
            LeantweenScript.AparecerTextoPunto(ganaP1 ? textoPointP1 : textoPointP2, textHolder);

        estado = ganaP1 ? estado.SaqueP1 : estado.SaqueP2;
        int sacador = ganaP1 ? 0 : 5;
        ball.transform.SetParent(personajes[sacador].transform);
        ball.transform.localPosition = ganaP1 ? OffsetBolaIzq : OffsetBolaDer;

        Deseleccionar();
        ColocarPersonajesIniciales();
        SfxPitido();
    }

    void ActualizarTurno()
    {
        if (estadoActual == estado) return;
        estadoActual = estado;
        if (displayPuntosScript != null && LlamaScriptsExternos()) displayPuntosScript.SumarTurnoDisplay();
    }

    bool LlamaScriptsExternos() => !scriptsExternosSincronizados || PhotonNetwork.IsMasterClient;
    void SfxRemate() { if (sfxScript != null && LlamaScriptsExternos()) sfxScript.PlayRemate(); }
    void SfxPitido() { if (sfxScript != null && LlamaScriptsExternos()) sfxScript.PlayPitido(); }

    void ColocarPersonajesIniciales()
    {
        Vector2Int[] pos = estado == estado.SaqueP2 ? posicionesInicialesSaque2 : posicionesInicialesSaque1;
        for (int i = 0; i < personajes.Length && i < pos.Length; i++)
            personajes[i].transform.position = new Vector3(pos[i].x + 0.5f, pos[i].y, 0f);
    }

    // ------------------------------------------------------------------ movimientos / animaciones
    IEnumerator VolarPelota(Vector3 a, Vector3 b, float duracion, float alturaMax, bool girar = false)
    {
        float t = 0f;
        if (ballSort != null) ballSort.usarYSuelo = true;
        while (t < duracion)
        {
            float k = t / duracion;
            Vector3 p = Vector3.Lerp(a, b, k);
            if (ballSort != null) ballSort.ySuelo = p.y;          // Y sin la altura del arco
            p.y += Mathf.Sin(k * Mathf.PI) * alturaMax;
            ball.transform.position = p;
            if (girar)
                ball.transform.rotation = Quaternion.Lerp(ball.transform.rotation, Quaternion.Euler(0, 360, 0), k);
            t += Time.deltaTime;
            yield return null;
        }
        ball.transform.position = b;
        if (ballSort != null) ballSort.usarYSuelo = false;
    }

    IEnumerator HitStop(float segundosReales)
    {
        Time.timeScale = 0f;
        yield return new WaitForSecondsRealtime(segundosReales);
        Time.timeScale = 1f;
    }

    // NOTA: se conserva la matemática original (start +0.5 / end -0.5 en Y). Si ves un "salto" al empezar a caminar, es esto.
    public IEnumerator MovimientoPersonaje(Vector3 start, Vector3 end, GameObject personaje)
    {
        float duration = 1.0f;
        float elapsedTime = 0;
        Vector3 startPosition = new Vector3(start.x, start.y + 0.5f, start.z);
        Vector3 endPosition = new Vector3(end.x, end.y - 0.5f, end.z);
        Animator anim = personaje.GetComponentInChildren<Animator>();

        if (anim != null) anim.SetBool("IsMoving", true);
        while (elapsedTime < duration)
        {
            personaje.transform.position = Vector3.Lerp(startPosition, endPosition, elapsedTime / duration);
            elapsedTime += Time.deltaTime;
            yield return null;
        }
        personaje.transform.position = endPosition;
        if (anim != null) anim.SetBool("IsMoving", false);
    }

    Animator Anim(int idx) => personajes[idx].GetComponentInChildren<Animator>();
    void SetTrigger(int idx, string n) { Animator a = Anim(idx); if (a != null) a.SetTrigger(n); }
    void SetBool(int idx, string n, bool v) { Animator a = Anim(idx); if (a != null) a.SetBool(n, v); }

    public void DescongelarAnimaciones()
    {
        foreach (GameObject p in personajes)
        {
            Animator a = p.GetComponentInChildren<Animator>();
            if (a != null) a.speed = 1;
        }
    }

    // ------------------------------------------------------------------ cuadrícula
    void InstanciarCasillas()
    {
        for (int x = -17; x <= 19; x++)
        {
            for (int y = -9; y <= 3; y++)
            {
                Vector3 worldPosition = new Vector3(x + 0.5f, y + 0.5f, 0f);
                GameObject casilla = Instantiate(casillaIluminadaPrefab, worldPosition, Quaternion.identity);
                casilla.tag = "Iluminada";
                casilla.SetActive(true);
                casillasPorPosicion[new Vector2Int(x, y)] = casilla;
            }
        }
    }

    void DesactivarCasillasIluminadas()
    {
        foreach (var casilla in casillasPorPosicion.Values) casilla.SetActive(false);
    }

    void MostrarCasillasAlcanzables()
    {
        DesactivarCasillasIluminadas();
        foreach (var tile in GetReachableTiles(GridDe(indiceActual), maxMovementRange))
            if (casillasPorPosicion.ContainsKey(tile)) casillasPorPosicion[tile].SetActive(true);
    }

    public void MostrarLadoContrario()
    {
        DesactivarCasillasIluminadas();
        if (personajeActual == null) return;
        const int limiteX = 1;
        bool izquierda = personajeActual.transform.position.x <= limiteX;

        foreach (var kv in casillasPorPosicion)
        {
            if (izquierda && kv.Key.x > limiteX) kv.Value.SetActive(true);
            else if (!izquierda && kv.Key.x < limiteX) kv.Value.SetActive(true);
        }
    }

    List<Vector2Int> OpcionesDeArmar(int idx)
    {
        var l = new List<Vector2Int>();
        if (idx == 9)
        {
            l.Add(GetGridPosition(personajes[8].transform.position + new Vector3(-2, 4, 0)));
            l.Add(GetGridPosition(personajes[7].transform.position + new Vector3(-2, 4, 0)));
        }
        else if (idx == 4)
        {
            l.Add(GetGridPosition(personajes[3].transform.position + new Vector3(1, 4, 0)));
            l.Add(GetGridPosition(personajes[2].transform.position + new Vector3(1, 4, 0)));
        }
        return l;
    }

    void MostrarOpcionesDeArmar()
    {
        DesactivarCasillasIluminadas();
        foreach (var t in OpcionesDeArmar(indiceActual))
            if (casillasPorPosicion.ContainsKey(t)) casillasPorPosicion[t].SetActive(true);
    }

    /// <summary>Casilla activa bajo el mouse. Las casillas ocupan [x, x+1) x [y, y+1), por eso FloorToInt (antes RoundToInt).</summary>
    bool CasillaActivaBajoMouse(out Vector2Int tile)
    {
        tile = Vector2Int.zero;
        if (Camera.main == null) return false;
        Vector3 w = Camera.main.ScreenToWorldPoint(Input.mousePosition);
        tile = new Vector2Int(Mathf.FloorToInt(w.x), Mathf.FloorToInt(w.y));
        return casillasPorPosicion.TryGetValue(tile, out GameObject c) && c.activeSelf;
    }

    Vector2Int GridDe(int idx)
    {
        GameObject p = personajes[idx];
        PersonajeScript ps = p.GetComponent<PersonajeScript>();
        return ps != null ? ps.GetGridPosition(p.transform.position) : GetGridPosition(p.transform.position);
    }

    Vector2Int GetGridPosition(Vector3 worldPosition)
    {
        return new Vector2Int(Mathf.RoundToInt(worldPosition.x), Mathf.RoundToInt(worldPosition.y));
    }

    float CalcularDistancia(GameObject personaje, Vector2Int casillaObjetivo)
    {
        Transform pies = personaje.transform.childCount > 2 ? personaje.transform.GetChild(2) : personaje.transform;
        return Vector2Int.Distance(GetGridPosition(pies.position), casillaObjetivo);
    }

    bool IsTileAccessible(Vector2Int tile)
    {
        if (casillasBloqueadas.Contains(tile)) return false;
        if (tile.x >= -17 && tile.x <= 19 && tile.y >= -9 && tile.y <= -8) return false;
        return true;
    }

    List<Vector2Int> GetReachableTiles(Vector2Int startTile, int maxRange)
    {
        var reachable = new List<Vector2Int>();
        var queue = new Queue<Vector2Int>();
        var distances = new Dictionary<Vector2Int, int> { [startTile] = 0 };
        queue.Enqueue(startTile);

        Vector2Int[] dirs = { new Vector2Int(0, 1), new Vector2Int(0, -1), new Vector2Int(-1, 0), new Vector2Int(1, 0) };

        while (queue.Count > 0)
        {
            Vector2Int cur = queue.Dequeue();
            int d = distances[cur];
            foreach (var dir in dirs)
            {
                Vector2Int n = cur + dir;
                if (distances.ContainsKey(n) || !IsTileAccessible(n)) continue;
                if (d + 1 > maxRange) continue;
                distances[n] = d + 1;
                queue.Enqueue(n);
                reachable.Add(n);
            }
        }
        return reachable;
    }

    // ------------------------------------------------------------------ desconexiones
    public override void OnPlayerLeftRoom(Player otherPlayer)
    {
        Debug.LogWarning("El otro jugador salió de la sala. Volviendo al lobby.");
        PhotonNetwork.LeaveRoom();
    }

    public override void OnLeftRoom()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(escenaLobby);
    }

    public override void OnDisconnected(DisconnectCause cause)
    {
        Time.timeScale = 1f;
        if (!PhotonNetwork.OfflineMode) SceneManager.LoadScene(escenaMenu);
    }
}
