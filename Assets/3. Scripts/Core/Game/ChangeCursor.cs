using UnityEngine;

public class ChangeCursor : MonoBehaviour
{
    [SerializeField] Texture2D source;
    [SerializeField] Vector2 hotspotRatio = new Vector2(0.5f, 0.5f); // 조준선: 0.5, 0.5 / 화살표: 0.05, 0.05
    [SerializeField] float referenceHeight = 1080f;
    [SerializeField, Range(16, 512)] int sizeAtReference = 96; // 1080p에서의 커서 크기
    [SerializeField] int minSize = 24;
    [SerializeField] int maxSize = 512;

    Texture2D current;
    int lastScreenW, lastScreenH, appliedSize = -1;

    void Start()
    {
        Refresh(true);
    }

    void Update()
    {
        if (Screen.width != lastScreenW || Screen.height != lastScreenH)
            Refresh(false);
    }

    public void SetBaseSize(int newSize)
    {
        sizeAtReference = newSize;
        Refresh(true);
    }

    void Refresh(bool force)
    {
        lastScreenW = Screen.width;
        lastScreenH = Screen.height;

        int s = Mathf.RoundToInt(sizeAtReference * (Screen.height / referenceHeight));
        s = Mathf.Clamp(s, minSize, Mathf.Min(maxSize, source.width));
        if (s % 2 == 1) s++; // 짝수로 맞춰야 중앙 핫스팟이 정확함

        if (!force && s == appliedSize) return;
        appliedSize = s;

        if (current != null) Destroy(current);
        current = Resize(source, s);
        Cursor.SetCursor(current, new Vector2(s * hotspotRatio.x, s * hotspotRatio.y), CursorMode.ForceSoftware);
    }

    static Texture2D Resize(Texture2D src, int s)
    {
        RenderTexture rt = RenderTexture.GetTemporary(s, s, 0, RenderTextureFormat.ARGB32);
        rt.filterMode = FilterMode.Bilinear;

        RenderTexture prev = RenderTexture.active;
        Graphics.Blit(src, rt);
        RenderTexture.active = rt;

        Texture2D dst = new Texture2D(s, s, TextureFormat.RGBA32, false);
        dst.ReadPixels(new Rect(0, 0, s, s), 0, 0);
        dst.Apply();

        RenderTexture.active = prev;
        RenderTexture.ReleaseTemporary(rt);
        return dst;
    }

    void OnValidate()
    {
        if (Application.isPlaying && source != null) Refresh(true);
    }

    void OnDestroy()
    {
        Cursor.SetCursor(null, Vector2.zero, CursorMode.Auto);
        if (current != null) Destroy(current);
    }
}