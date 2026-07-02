# Detection Models

Model weights are local runtime assets and are excluded from Git. The machine-readable
source of paths, revisions, checksums, class order, input shapes, and licenses is
`models/manifest.json`.

## Pyronear early-smoke detector

- Repository: https://huggingface.co/pyronear/yolo11s_sensitive-detector_v1.0.0
- Revision: `bdc41e31fc46dfe6dc10dc18d7706fdec67509cb`
- Architecture and input: YOLO11s, 1024 x 1024
- Embedded class: `item`; class exposed by this integration: `smoke`
- Local path: `models/pyronear-smoke/best.onnx`
- Local ONNX SHA-256: `A3D7D567F6AC868CB1C2E38DC50D90B9F05D2608056D2B5AB73BC6A5CBFDD8E9`
- Download archive SHA-256: `E694608550F04C9367484D792921FFF822715E27D6A9CBA672AFEF88008B2D4C`
- Model-card license: Apache-2.0
- Embedded ONNX metadata license: AGPL-3.0

Download `onnx_cpu.tar.gz` from the pinned revision, extract `best.onnx` to the local
path, and verify it as described below. The two license declarations conflict, so treat
AGPL-3.0 as applicable until the publisher clarifies the export license. Do not
redistribute the weight through this repository.

This detector targets early wildfire smoke. It is not a general fire, person, vehicle,
or building detector. A zero result on close-range flame video is valid and does not
establish absence.

## Ultralytics YOLO11n COCO detector

- Source: https://github.com/ultralytics/assets/releases/download/v8.3.0/yolo11n.onnx
- Architecture and input: YOLO11n, 640 x 640 letterboxed
- Classes: COCO 80 classes
- Local path: `models/yolo11-coco/yolo11n.onnx`
- SHA-256: `634279B40C07C6391472C51AD45B81EBC48706A9A1FE72DD3396322ACD0C053B`
- Embedded ONNX metadata license: AGPL-3.0

COCO includes people and vehicles, but not `building`, `fire`, or `smoke`.

## Fire and smoke detector

- Repository: https://huggingface.co/DarshanM0di/fireandsmoke
- Source file: `best (4).onnx`
- Architecture and input: YOLO26n, 640 x 640
- Ordered class IDs: `0 = smoke`, `1 = fire`
- Local path: `models/fire-smoke/best.onnx`
- SHA-256: `5043E0EFD1D474BCC901716E97946B8F8A787E4BD29451891F8DCCFBE93322B6`
- Model-card license: MIT
- Embedded ONNX metadata license: AGPL-3.0

The model produces end-to-end, NMS-free detections. Treat its published metrics as
model-card claims until reproduced with project test scenes. The license declarations
conflict, so treat AGPL-3.0 as applicable until clarified and do not redistribute the
weight here.

## YOLO-World building prompt detector

- Base model: `yolov8s-worldv2.pt`
- Embedded prompts, in order: `building`, `fire`, `smoke`
- Local path: `models/yolo-world/building-fire-smoke.pt`
- SHA-256: `16666BD083C5C816F23A1F56DAAA6AC296A2BCB7300B96BD448C7D5DB098E549`
- Runtime extra: `pip install -e ".[world]"`
- Embedded metadata license: AGPL-3.0

This open-vocabulary component is experimental. A zero result means the model did not
confirm a building at the configured threshold; it does not establish absence.

To recreate the prompt-specific artifact with the pinned Ultralytics dependency range:

```python
from ultralytics import YOLO

model = YOLO("yolov8s-worldv2.pt")
model.set_classes(["building", "fire", "smoke"])
model.save("models/yolo-world/building-fire-smoke.pt")
```

Verify the resulting checksum. Serialization may differ across dependency versions;
the manifest checksum remains the acceptance criterion for the current artifact.

## Grounding DINO building detector

- Model: `IDEA-Research/grounding-dino-tiny`
- Revision: `e95baf97813aa3b7ac652323ffca8f3e6c0d308d`
- Prompt: `building`
- Default box threshold: `0.40`
- Default text threshold: `0.25`
- Runtime extra: `pip install -e ".[grounding]"`
- Model-card license: Apache-2.0

The Hugging Face cache is outside Git. Results are filtered with class-agnostic NMS at
IoU 0.50 before conversion to the normalized GCS bounding-box contract.

## Integrity verification

After downloading or replacing any model, run:

```powershell
cd backend
.venv\Scripts\python -m gcs_backend.verify_models
```

The verifier fails on missing artifacts, checksum mismatches, incompatible ONNX input
shapes, changed class order, or embedded-license mismatches. A successful checksum only
identifies the exact artifact; it does not establish accuracy or legal compatibility.
