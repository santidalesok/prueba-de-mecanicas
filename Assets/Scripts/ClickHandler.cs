using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// Solo informa al gameManager de qué personaje se tocó (0-4 equipo izquierdo / master, 5-9 equipo derecho).
/// Las reglas de qué botones aparecen viven ahora en gameManager.AccionPermitida().
/// </summary>
public class ClickHandler : MonoBehaviour
{
    public gameManager GameManager;
    public int personajeIndice;

    private void OnMouseDown()
    {
        if (EventSystem.current != null && EventSystem.current.IsPointerOverGameObject()) return;
        GameManager.SeleccionarPersonaje(personajeIndice);
    }
}
