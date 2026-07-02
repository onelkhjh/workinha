from __future__ import annotations

import argparse
import ast
import hashlib
import json
from pathlib import Path

import onnxruntime as ort


ROOT = Path(__file__).resolve().parents[3]
DEFAULT_MANIFEST = ROOT / "models" / "manifest.json"


def _sha256(path: Path) -> str:
    digest = hashlib.sha256()
    with path.open("rb") as stream:
        for chunk in iter(lambda: stream.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest().upper()


def _ordered_names(raw: str) -> list[str]:
    names = ast.literal_eval(raw)
    if not isinstance(names, dict) or set(names) != set(range(len(names))):
        raise ValueError("class IDs are not contiguous from zero")
    return [names[index] for index in range(len(names))]


def verify(manifest_path: Path = DEFAULT_MANIFEST) -> list[str]:
    manifest = json.loads(manifest_path.read_text(encoding="utf-8"))
    if manifest.get("schema_version") != "1.0":
        raise ValueError("unsupported model manifest schema")
    messages: list[str] = []
    for entry in manifest["models"] + manifest.get("artifacts", []):
        local_path = entry.get("local_path")
        if local_path is None:
            if not entry.get("revision"):
                raise ValueError(f'{entry["model_id"]}: remote revision is not pinned')
            messages.append(f'{entry["model_id"]}: remote revision pinned')
            continue
        path = ROOT / local_path
        if not path.is_file():
            raise FileNotFoundError(f"missing model artifact: {path}")
        actual_hash = _sha256(path)
        if actual_hash != entry["sha256"].upper():
            raise ValueError(f"{local_path}: SHA-256 mismatch")
        if entry.get("format") == "onnx":
            session = ort.InferenceSession(str(path), providers=["CPUExecutionProvider"])
            actual_shape = session.get_inputs()[0].shape
            if actual_shape != entry["input_shape"]:
                raise ValueError(
                    f"{local_path}: input shape {actual_shape} != {entry['input_shape']}"
                )
            metadata = session.get_modelmeta().custom_metadata_map
            names = _ordered_names(metadata.get("names", ""))
            expected_names = entry.get("embedded_classes")
            expected_count = entry.get("embedded_class_count")
            if expected_names is not None and names != expected_names:
                raise ValueError(f"{local_path}: classes {names} != {expected_names}")
            if expected_count is not None and len(names) != expected_count:
                raise ValueError(f"{local_path}: class count {len(names)} != {expected_count}")
            embedded_license = entry.get("embedded_license")
            if embedded_license and embedded_license not in metadata.get("license", ""):
                raise ValueError(f"{local_path}: embedded license mismatch")
        messages.append(f"{local_path}: verified")
    return messages


def main() -> None:
    parser = argparse.ArgumentParser(description="Verify local model artifacts")
    parser.add_argument("--manifest", type=Path, default=DEFAULT_MANIFEST)
    args = parser.parse_args()
    for message in verify(args.manifest):
        print(f"OK {message}")


if __name__ == "__main__":
    main()
