using System;
using System.Collections.Generic;
using System.Globalization;
using Unity.InferenceEngine;
using UnityEngine;
using UnityEngine.LightTransport;
using UnityEngine.Timeline;

public class FaceDetector : MonoBehaviour
{
    [Header("BlazeFace ONNX 模型（ModelAsset）")]
    public ModelAsset modelAsset;

    [Header("BlazeFace 官方 anchors 表（CSV, TextAsset）")]
    public TextAsset anchorsCsv;

    private Model runtimeModel;
    private Worker worker;

    // 每个 anchor: (cx, cy, w, h)，全部是归一化到 [0,1] 的值
    private Vector4[] anchors;

    private const int InputSize = 128;     // 你的模型输入是 128x128
    private const float ScoreThreshold = 0.6f; // 置信度阈值（可调）

    void Start()
    {
        if (modelAsset == null)
        {
            Debug.LogError("FaceDetector: 未设置 ModelAsset！");
            return;
        }

        if (anchorsCsv == null)
        {
            Debug.LogError("FaceDetector: 未设置 anchorsCsv！（请拖入官方 anchors.csv）");
            return;
        }

        // 1. 加载模型
        runtimeModel = ModelLoader.Load(modelAsset);

        // 2. 创建 Worker（GPUCompute 在手机上表现较好，也可改 CPU）
        worker = new Worker(runtimeModel, BackendType.GPUCompute);

        Debug.Log("Sentis 2.4 BlazeFace FaceDetector 已初始化");

        // 3. 加载 anchors（官方固定表）
        anchors = LoadAnchorsFromCsv(anchorsCsv);
        Debug.Log($"已加载 anchors 数量: {anchors.Length}");

        // 4. 打印输入 / 输出信息（方便你调试）
        foreach (var input in runtimeModel.inputs)
        {
            Debug.Log($"模型输入名称: {input.name}, dynamic shape: {input.shape}");
        }

        foreach (var output in runtimeModel.outputs)
        {
            Debug.Log($"模型输出名称: {output.name}");
        }
    }

    /// <summary>
    /// 摄像头帧 → 人脸框（返回的是归一化到 0-1 的 Rect）
    /// </summary>
    public Rect[] DetectFaces(Texture2D tex)
    {
        if (tex == null || worker == null || anchors == null)
            return Array.Empty<Rect>();

        // 1. 预处理：Texture2D → Tensor<float> (1, 128, 128, 3) NHWC
        Tensor<float> input = Preprocess(tex);

        // 2. 设置输入（你的输入名是 "input"）
        worker.SetInput("input", input);

        // 3. 执行推理
        worker.Schedule();

        // 4. 分别取出两个输出张量
        Tensor<float> rawBoxes = worker.PeekOutput("regressors") as Tensor<float>;
        Tensor<float> rawScores = worker.PeekOutput("classificators") as Tensor<float>;

        // 5. 解析输出 → 若干人脸框（归一化坐标）
        Rect[] faces = ParseOutput(rawBoxes, rawScores);

        // 6. 释放 Tensor
        input.Dispose();
        rawBoxes.Dispose();
        rawScores.Dispose();

        return faces;
    }

    /// <summary>
    /// 把摄像头图像转成 BlazeFace 的输入 Tensor (1,128,128,3) —— NHWC
    /// </summary>
    private Tensor<float> Preprocess(Texture2D tex)
    {
        int size = 128;

        // ❶ 手动缩放（避免 ConvertTexture 的平台兼容性问题）
        Texture2D resized = new Texture2D(size, size, TextureFormat.RGB24, false);
        ResizeTexture(tex, resized);

        // ❷ 创建 NHWC TensorShape
        TensorShape shape = new TensorShape(1, size, size, 3);
        Tensor<float> input = new Tensor<float>(shape);

        // ❸ 设置 TensorLayout = NHWC（不用 Channels，不用 Dimensions）
        var transform = new TextureTransform()
            .SetTensorLayout(TensorLayout.NHWC);

        // ❹ 转 Tensor（会自动根据 shape 写入 3 channel）
        TextureConverter.ToTensor(resized, input, transform);

        return input;
    }

    /// <summary>
    /// 从官方 anchors.csv 中加载 896 个 anchor
    /// 每行: x_center,y_center,width,height （全部归一化到 0-1）
    /// </summary>
    private Vector4[] LoadAnchorsFromCsv(TextAsset csv)
    {
        var lines = csv.text.Split(new[] { '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries);
        var list = new List<Vector4>(lines.Length);
        var ci = CultureInfo.InvariantCulture;

        foreach (var line in lines)
        {
            var parts = line.Split(',');
            if (parts.Length < 4) continue;

            float cx = float.Parse(parts[0], ci);
            float cy = float.Parse(parts[1], ci);
            float w = float.Parse(parts[2], ci);
            float h = float.Parse(parts[3], ci);

            list.Add(new Vector4(cx, cy, w, h));
        }

        return list.ToArray();
    }

    /// <summary>
    /// 把 regressors + classificators + anchors 解码为若干个 0-1 归一化的 Rect（y 从上往下）
    /// 逻辑参考 Unity 官方 BlazeFace 示例（做了简化：只做阈值筛选 + 不做 NMS）
    /// </summary>
    private Rect[] ParseOutput(Tensor<float> rawBoxes, Tensor<float> rawScores)
    {
        // 1. GPU → CPU （关键一步）
        Tensor<float> boxes = rawBoxes.ReadbackAndClone() as Tensor<float>;
        Tensor<float> scores = rawScores.ReadbackAndClone() as Tensor<float>;

        int numAnchors = scores.shape[1];
        List<Rect> results = new List<Rect>();

        for (int i = 0; i < numAnchors; i++)
        {
            // 2. 读取 score（从 CPU Tensor 读）
            float logit = scores[0, i, 0];
            float prob = 1f / (1f + Mathf.Exp(-logit));
            if (prob < 0.6f) continue;

            // 3. 读取 box（从 CPU Tensor 读）
            float dx = boxes[0, i, 0];
            float dy = boxes[0, i, 1];
            float w = boxes[0, i, 2];
            float h = boxes[0, i, 3];

            Vector4 anc = anchors[i];

            // BlazeFace 解码（你之前代码里的）
            float cx = dx + anc.x * InputSize;
            float cy = dy + anc.y * InputSize;

            float halfW = w * 0.5f;
            float halfH = h * 0.5f;

            float xmin = (cx - halfW) / InputSize;
            float ymin = (cy - halfH) / InputSize;
            float xmax = (cx + halfW) / InputSize;
            float ymax = (cy + halfH) / InputSize;

            xmin = Mathf.Clamp01(xmin);
            ymin = Mathf.Clamp01(ymin);
            xmax = Mathf.Clamp01(xmax);
            ymax = Mathf.Clamp01(ymax);

            float bw = xmax - xmin;
            float bh = ymax - ymin;

            if (bw > 0 && bh > 0)
                results.Add(new Rect(xmin, ymin, bw, bh));
        }

        // 释放 CPU 拷贝
        boxes.Dispose();
        scores.Dispose();

        Rect[] nms = ApplyNMS(results);
        return nms;
    }

    private void ResizeTexture(Texture2D source, Texture2D target)
    {
        Color32[] src = source.GetPixels32();
        Color32[] dst = new Color32[target.width * target.height];

        float xRatio = (float)source.width / target.width;
        float yRatio = (float)source.height / target.height;

        for (int y = 0; y < target.height; y++)
        {
            for (int x = 0; x < target.width; x++)
            {
                int srcX = Mathf.FloorToInt(x * xRatio);
                int srcY = Mathf.FloorToInt(y * yRatio);
                dst[y * target.width + x] = src[srcY * source.width + srcX];
            }
        }
        target.SetPixels32(dst);
        target.Apply();
    }

    private Rect[] ApplyNMS(List<Rect> boxes, float iouThreshold = 0.3f)
    {
        if (boxes.Count == 0)
            return new Rect[0];

        List<Rect> finalBoxes = new List<Rect>();

        // 按面积从大到小排序（或者按 score——你可以扩展为 (Rect, score)）
        boxes.Sort((a, b) => (b.width * b.height).CompareTo(a.width * a.height));

        bool[] removed = new bool[boxes.Count];

        for (int i = 0; i < boxes.Count; i++)
        {
            if (removed[i]) continue;

            Rect a = boxes[i];
            finalBoxes.Add(a);

            for (int j = i + 1; j < boxes.Count; j++)
            {
                if (removed[j]) continue;

                Rect b = boxes[j];

                float iou = ComputeIOU(a, b);
                if (iou > iouThreshold)
                {
                    removed[j] = true;
                }
            }
        }

        return finalBoxes.ToArray();
    }

    private float ComputeIOU(Rect a, Rect b)
    {
        float x1 = Mathf.Max(a.xMin, b.xMin);
        float y1 = Mathf.Max(a.yMin, b.yMin);
        float x2 = Mathf.Min(a.xMax, b.xMax);
        float y2 = Mathf.Min(a.yMax, b.yMax);

        float inter = Mathf.Max(0, x2 - x1) * Mathf.Max(0, y2 - y1);
        float union = a.width * a.height + b.width * b.height - inter;

        if (union <= 0) return 0;
        return inter / union;
    }
}
