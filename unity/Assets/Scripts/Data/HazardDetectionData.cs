using System;
using UnityEngine;

namespace IwGcs.Data
{
    [Serializable] public sealed class HazardDetectionFile
    {
        public string schema_version;
        public string time_basis;
        public HazardVideoInfo video;
        public HazardAnalysisInfo analysis;
        public HazardDetectionSample[] samples;
    }
    [Serializable] public sealed class HazardVideoInfo
    { public string path; public int width; public int height; public float fps; public int frame_count; public long duration_ns; }
    [Serializable] public sealed class HazardAnalysisInfo
    { public string model; public string model_sha256; public string[] classes; public float confidence_threshold; public float sample_fps; public string device; }
    [Serializable] public sealed class HazardDetectionSample
    { public long session_time_ns; public long timestamp_ns; public HazardObject[] objects; }
    [Serializable] public sealed class HazardObject
    { public string object_id; public string class_name; public float confidence; public float adjusted_confidence; public HazardBoundingBox bounding_box; public string source_model; }
    [Serializable] public sealed class HazardBoundingBox
    {
        public float x; public float y; public float width; public float height;
        public bool IsNormalized => x >= 0f && y >= 0f && width >= 0f && height >= 0f && x + width <= 1.0001f && y + height <= 1.0001f;
    }
}
