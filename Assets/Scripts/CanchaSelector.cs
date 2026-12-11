using UnityEngine;
using UnityEngine.UI;
using Photon.Pun;
using Photon.Realtime;
using Hashtable = ExitGames.Client.Photon.Hashtable;

/// <summary>
/// Selector de cancha del lobby. Va en un objeto DENTRO de roomPanel.
/// Solo el anfitrión (master) cambia la cancha; el valor queda en las propiedades de la sala
/// (clave "cancha") y el otro jugador lo ve actualizarse en vivo.
/// </summary>
public class CanchaSelector : MonoBehaviourPunCallbacks
{
    public const string Clave = "cancha";

    [Tooltip("Nombre de cada cancha, en el mismo orden que la lista 'Canchas' del gameManager.")]
    public string[] nombres;
    [Tooltip("Imagen de vista previa de cada cancha (opcional, mismo orden).")]
    public Sprite[] previews;

    public Text txtNombre;
    public Image imgPreview;
    public GameObject flechaIzquierda;
    public GameObject flechaDerecha;

    public override void OnEnable()
    {
        base.OnEnable();
        Refrescar();
    }

    int Total => nombres != null ? nombres.Length : 0;

    int Actual()
    {
        if (PhotonNetwork.CurrentRoom != null &&
            PhotonNetwork.CurrentRoom.CustomProperties.TryGetValue(Clave, out object v))
        {
            int c = System.Convert.ToInt32(v);
            if (c >= 0 && c < Total) return c;
        }
        return 0;
    }

    public void OnClickFlechaDerecha() { Cambiar(+1); }
    public void OnClickFlechaIzquierda() { Cambiar(-1); }

    void Cambiar(int delta)
    {
        if (!PhotonNetwork.InRoom || !PhotonNetwork.IsMasterClient || Total == 0) return;
        int nueva = (Actual() + delta + Total) % Total;
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { { Clave, nueva } });
    }

    public override void OnRoomPropertiesUpdate(Hashtable propertiesThatChanged)
    {
        if (propertiesThatChanged.ContainsKey(Clave)) Refrescar();
    }

    public override void OnMasterClientSwitched(Player newMasterClient)
    {
        Refrescar();
    }

    void Refrescar()
    {
        if (!PhotonNetwork.InRoom || Total == 0) return;
        int c = Actual();

        if (txtNombre != null) txtNombre.text = nombres[c];
        if (imgPreview != null && previews != null && c < previews.Length && previews[c] != null)
            imgPreview.sprite = previews[c];

        bool soyAnfitrion = PhotonNetwork.IsMasterClient;
        if (flechaIzquierda != null) flechaIzquierda.SetActive(soyAnfitrion);
        if (flechaDerecha != null) flechaDerecha.SetActive(soyAnfitrion);
    }
}
