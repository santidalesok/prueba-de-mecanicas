using UnityEngine;

/// <summary>
/// Ordena los sprites por altura en pantalla (Y): lo que está más abajo se dibuja delante.
/// Ponerlo en la RAÍZ de cada personaje (pies), en la pelota y en cualquier objeto que deba
/// mezclarse con ellos (red, gaviota, sombrillas). Todos en el mismo Sorting Layer.
/// </summary>
public class YSort : MonoBehaviour
{
    [Tooltip("Objeto cuya Y manda. Vacío = este mismo objeto. En personajes: la raíz (los pies).")]
    public Transform referencia;
    [Tooltip("Se suma a la Y. Positivo = el objeto se considera más atrás (se dibuja detrás). Pelota: probá -0.5.")]
    public float offsetY = 0f;
    [Tooltip("Cuánto cambia el orden por unidad de Y.")]
    public int multiplicador = 100;
    [Tooltip("Orden mínimo sobre el que se calcula. Los fondos deben tener un Order in Layer MUY menor (ej. -2000).")]
    public int ordenBase = 0;

    // Lo usa gameManager mientras la pelota vuela: Y "del suelo" sin la altura del arco.
    [HideInInspector] public bool usarYSuelo;
    [HideInInspector] public float ySuelo;

    SpriteRenderer[] renderers;
    int[] relativo;

    void Awake()
    {
        renderers = GetComponentsInChildren<SpriteRenderer>(true);
        relativo = new int[renderers.Length];
        int min = int.MaxValue;
        foreach (var r in renderers) if (r.sortingOrder < min) min = r.sortingOrder;
        for (int i = 0; i < renderers.Length; i++) relativo[i] = renderers[i].sortingOrder - min;   // conserva el orden interno (ej. la flecha de selección)
    }

    float YActual()
    {
        float y = usarYSuelo ? ySuelo : (referencia != null ? referencia : transform).position.y;
        return y + offsetY;
    }

    void LateUpdate()
    {
        float y;
        YSort portador = transform.parent != null ? transform.parent.GetComponentInParent<YSort>() : null;
        if (portador != null) y = portador.YActual() - 0.05f;     // en las manos de un jugador: siempre delante de él
        else y = YActual();

        int orden = ordenBase - Mathf.RoundToInt(y * multiplicador);
        for (int i = 0; i < renderers.Length; i++)
            if (renderers[i] != null) renderers[i].sortingOrder = orden + relativo[i];
    }
}
