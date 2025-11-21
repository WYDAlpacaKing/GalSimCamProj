using UnityEngine;

public class FaceDetectionController : MonoBehaviour
{
    public CameraManager cameraManager;
    public FaceDetector faceDetector;
    public RectDrawer drawer;

    private float detectInterval = 0.08f; // 每 0.1 秒推理一次（6~10 FPS）
    private float timer = 0f;

    void Update()
    {
        if (cameraManager == null || faceDetector == null)
            return;

        timer += Time.deltaTime;
        if (timer < detectInterval) return;
        timer = 0f;

        // 1. 获取摄像头帧
        Texture2D frame = cameraManager.GetFrameTexture2D();
        if (frame == null) return;

        // 2. 推理人脸
        Rect[] faces = faceDetector.DetectFaces(frame);

        drawer.DrawFaces(faces);  // <--- 关键

        // 3. 输出调试信息（你以后可以改成画框）
        Debug.Log("检测到人脸数量: " + faces.Length);

        foreach (Rect r in faces)
        {
            Debug.Log($"Face Rect (normalized): x={r.x}, y={r.y}, w={r.width}, h={r.height}");
        }
    }
}
