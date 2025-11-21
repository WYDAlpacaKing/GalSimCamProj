using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class RectDrawer : MonoBehaviour
{
    [Header("显示摄像头画面的 RawImage")]
    public RawImage cameraView;

    [Header("用来画框的 UI 元素（一个 Image 就行）")]
    public RectTransform faceBox;

    [Header("所在 Canvas 的 RectTransform")]
    public RectTransform canvasRect;

    [Header("校正参数（你可以在 Inspector 手动微调）")]
    public float offsetX = 0f;  // 水平偏移（像素）
    public float offsetY = 0f;  // 垂直偏移（像素）
    public float scaleX = 1f;   // 水平缩放（百分比用 1.0）
    public float scaleY = 1f;   // 垂直缩放（百分比）

    public void DrawFaces(Rect[] faces)
    {
        if (cameraView == null || faceBox == null || canvasRect == null)
        {
            Debug.LogError("RectDrawer 引用未设置！");
            return;
        }

        if (faces == null || faces.Length == 0)
        {
            faceBox.gameObject.SetActive(false);
            return;
        }

        faceBox.gameObject.SetActive(true);

        Rect fr = faces[0];

        RectTransform rt = cameraView.rectTransform;

        // RawImage 可视区大小
        float rawW = rt.rect.width;
        float rawH = rt.rect.height;

        // 视频原始尺寸
        float texW = cameraView.texture.width;
        float texH = cameraView.texture.height;

        float videoRatio = texW / texH;
        float rawRatio = rawW / rawH;

        float drawW = rawW;
        float drawH = rawH;

        // 等比缩放计算
        if (videoRatio > rawRatio)
            drawH = rawW / videoRatio;
        else
            drawW = rawH * videoRatio;

        Vector2 videoPosInRaw =
            new Vector2((rawW - drawW) / 2f, (rawH - drawH) / 2f);

        Vector2 rawImagePos =
            rt.anchoredPosition - new Vector2(rawW * rt.pivot.x, rawH * rt.pivot.y);

        Vector2 videoPosInCanvas = rawImagePos + videoPosInRaw;

        // 镜像
        bool mirror = cameraView.uvRect.width < 0;

        float x = fr.x;
        if (mirror)
            x = 1f - fr.x - fr.width;

        // 映射
        float px = x * drawW;
        float py = (1f - fr.y - fr.height) * drawH;

        float bw = fr.width * drawW * scaleX;
        float bh = fr.height * drawH * scaleY;

        // 最终位置 + 偏移微调
        faceBox.anchoredPosition =
            videoPosInCanvas + new Vector2(px + offsetX, py + offsetY);

        faceBox.sizeDelta = new Vector2(bw, bh);
    }
}
