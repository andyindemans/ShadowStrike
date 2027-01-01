using UnityEngine;

// On the root of a stud wall: keeps the framing that is closed in between whole sheets from being drawn, until the
// first damage to any part of the wall. Collision is not affected.
public class DrywallFraming : MonoBehaviour
{
    //Refs #=======================#
    public Renderer[] enclosed;                      // not the plates, end studs, jack studs, headers and sills: those show

    //Runtime #====================#
    private DrywallPanel[] panels;

    private void Awake()
    {
        panels = GetComponentsInChildren<DrywallPanel>();
        for (int i = 0; i < panels.Length; i++) panels[i].OnDamaged += Reveal;
        SetVisible(false);
    }

    private void OnDestroy() => Unsubscribe();

    private void Reveal()
    {
        Unsubscribe();
        SetVisible(true);
    }

    private void Unsubscribe()
    {
        for (int i = 0; i < panels.Length; i++) panels[i].OnDamaged -= Reveal;
    }

    private void SetVisible(bool visible)
    {
        for (int i = 0; i < enclosed.Length; i++)
        {
            if (enclosed[i] != null) enclosed[i].enabled = visible;
        }
    }
}
