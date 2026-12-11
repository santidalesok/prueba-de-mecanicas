using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Photon.Pun;

public class marcadorScript : MonoBehaviour
{
    PhotonView viewMarcador;

    [Header("Marcador clásico (cancha original)")]
    public GameObject[] MarcadorLeft;
    public GameObject[] MarcadorRight;

    [Header("Marcador animado (sombrillas, cancha Beach) - opcional")]
    [Tooltip("Animator de la sombrilla del jugador izquierdo. Dejar vacío si no se usa.")]
    public Animator animadorLeft;
    [Tooltip("Animator de la sombrilla del jugador derecho. Dejar vacío si no se usa.")]
    public Animator animadorRight;
    [Tooltip("Sufijo del nombre de los estados del Animator izquierdo. Estado = \"0-1 Sombrilla J1\"")]
    public string sufijoLeft = "Sombrilla J1";
    [Tooltip("Sufijo del nombre de los estados del Animator derecho. Estado = \"0-1 Sombrilla J2\"")]
    public string sufijoRight = "Sombrilla J2";

    public int puntosLeft = 1;
    public int puntosRight = 1;

    public GameObject panelGanador;
    public Text txt_Ganador;

    void Awake()
    {
        viewMarcador = GetComponent<PhotonView>();
    }

    void Update()
    {
        if (puntosLeft >= 6)
        {
            panelGanador.SetActive(true);
            txt_Ganador.text = ("Ganador: Jugador Izquierda");
        }

        if (puntosRight >= 6)
        {
            panelGanador.SetActive(true);
            txt_Ganador.text = ("Ganador: Jugador Derecha");
        }
    }

    private void ActualizarMarcadorLeft()
    {
        if (puntosLeft < MarcadorLeft.Length)
        {
            if (MarcadorLeft[puntosLeft] != null) MarcadorLeft[puntosLeft].SetActive(true);
            if (puntosLeft > 0 && MarcadorLeft[puntosLeft - 1] != null) MarcadorLeft[puntosLeft - 1].SetActive(false);
        }
        AnimarSombrilla(animadorLeft, sufijoLeft, puntosLeft);
        puntosLeft++;
    }

    private void ActualizarMarcadorRight()
    {
        if (puntosRight < MarcadorRight.Length)
        {
            if (MarcadorRight[puntosRight] != null) MarcadorRight[puntosRight].SetActive(true);
            if (puntosRight > 0 && MarcadorRight[puntosRight - 1] != null) MarcadorRight[puntosRight - 1].SetActive(false);
        }
        AnimarSombrilla(animadorRight, sufijoRight, puntosRight);
        puntosRight++;
    }

    /// <summary>Lanza la animación "X-Y sufijo" (por ejemplo "0-1 Sombrilla J1") directamente por nombre de estado.</summary>
    private void AnimarSombrilla(Animator anim, string sufijo, int puntosActuales)
    {
        if (anim == null || !anim.gameObject.activeInHierarchy) return;
        if (puntosActuales < 1 || puntosActuales > 5) return;      // solo existen los clips 0-1 ... 4-5
        anim.Play((puntosActuales - 1) + "-" + puntosActuales + " " + sufijo, 0, 0f);
    }

    public void SumarPuntosLeft()
    {
        viewMarcador.RPC("SumarMarcadorLeft_RPC", RpcTarget.All);
    }

    public void SumarMarcadorRight()
    {
        viewMarcador.RPC("SumarMarcadorRight_RPC", RpcTarget.All);
    }

    [PunRPC]
    public void SumarMarcadorLeft_RPC()
    {
        ActualizarMarcadorLeft();
    }

    [PunRPC]
    public void SumarMarcadorRight_RPC()
    {
        ActualizarMarcadorRight();
    }
}
