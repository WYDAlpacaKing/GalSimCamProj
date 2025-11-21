using UnityEngine;
using UnityEngine.UI;

public class CameraManager : MonoBehaviour
{
    public RawImage display;
    private WebCamTexture camTexture;

    void Start()
    {
        StartCamera();
    }

    void StartCamera()
    {
        WebCamDevice[] devices = WebCamTexture.devices;
        if (devices.Length == 0)
        {
            Debug.Log("没有检测到摄像头");
            return;
        }

        camTexture = new WebCamTexture(devices[0].name, 1280, 720, 30);
        display.texture = camTexture;
        //display.material.mainTexture = camTexture;

        camTexture.Play();
    }

    /// <summary>
    /// 从摄像头取得 Texture2D 帧（转换）
    /// </summary>
    public Texture2D GetFrameTexture2D()
    {
        if (camTexture == null || !camTexture.didUpdateThisFrame)
            return null;

        Texture2D tex = new Texture2D(camTexture.width, camTexture.height, TextureFormat.RGB24, false);
        tex.SetPixels32(camTexture.GetPixels32());
        tex.Apply();

        return tex;
    }
}
