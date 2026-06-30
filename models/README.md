# Detection Models

## Pyronear early-smoke detector

- Repository: `pyronear/yolo11s_sensitive-detector_v1.0.0`
- Model card: https://huggingface.co/pyronear/yolo11s_sensitive-detector_v1.0.0
- Architecture: YOLO11s
- Input size: 1024 × 1024
- Target class exposed by this integration: `smoke`
- Model-card license: Apache-2.0
- Export metadata license: AGPL-3.0
- Local ONNX SHA-256: `A3D7D567F6AC868CB1C2E38DC50D90B9F05D2608056D2B5AB73BC6A5CBFDD8E9`
- Download archive SHA-256: `E694608550F04C9367484D792921FFF822715E27D6A9CBA672AFEF88008B2D4C`

The model card and embedded ONNX metadata expose different license labels. Treat the more restrictive AGPL-3.0 notice as applicable until the publisher clarifies the discrepancy. Do not redistribute the weight through this repository.

Download `onnx_cpu.tar.gz` from the model repository, extract `best.onnx` to `models/pyronear-smoke/best.onnx`, and verify the checksum above.

This model targets early wildfire smoke. It is not a general fire, person, vehicle, or building detector, and a zero-detection result on a close-range flame video is valid.
