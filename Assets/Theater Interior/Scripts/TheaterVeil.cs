using UnityEngine;
using UnityEngine.UI;

// A stereo-visible veil for the title, close-range mist and credits.
public sealed class TheaterVeil : MonoBehaviour
{
    Image fill;
    public Text Words { get; private set; }

    public static TheaterVeil Create(Camera camera)
    {
        var root = new GameObject("Theater overlay",typeof(Canvas));
        root.GetComponent<Canvas>().renderMode = RenderMode.WorldSpace;
        root.transform.SetParent(camera.transform,false);
        root.transform.localPosition = Vector3.forward*.85f;
        root.transform.localScale = Vector3.one*.001f;
        var veil = root.AddComponent<TheaterVeil>();
        veil.fill = new GameObject("Veil",typeof(Image)).GetComponent<Image>();
        veil.fill.transform.SetParent(root.transform,false);
        veil.fill.rectTransform.sizeDelta = new Vector2(10000,10000);
        veil.fill.raycastTarget = false;
        veil.Words = new GameObject("Text",typeof(Text)).GetComponent<Text>();
        veil.Words.transform.SetParent(root.transform,false);
        veil.Words.rectTransform.sizeDelta = new Vector2(770,430);
        veil.Words.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        veil.Words.alignment = TextAnchor.MiddleCenter;
        veil.Words.fontSize = 32;
        veil.Words.raycastTarget = false;
        return veil;
    }

    public void Tint(Color color,float alpha)
    {
        color.a = alpha;
        fill.color = color;
    }
}
