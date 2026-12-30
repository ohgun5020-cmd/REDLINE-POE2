"""Fetch the three immutable PaddleOCR models. Never accept a partial file."""
from pathlib import Path
import argparse
import hashlib
import json
import os
import tempfile
import time
import urllib.request

DEST = Path(__file__).resolve().parents[1] / "desktop/models"
# Repository, revision, weights SHA-256, configuration SHA-256, converted dictionary SHA-256.
FILES = {
    "ko": ("korean_PP-OCRv5_mobile_rec_onnx", "5c6f574b8e2230adf4287b33e736d71b9fabd28e",
           "92f0b7785e64fc9090106a241cf4c1eb97472824558272751b88a2a4476d3a08",
           "f757fa1c40e99edcf27e9cce879b93eb2a51fa46f5ef39095689b8c37dd75998",
           "34108ff074b9461c178e26081832ab4403f2d1b6fc2057537b69310e64cb65a1"),
    "en": ("en_PP-OCRv5_mobile_rec_onnx", "3fafbc3b5dcf93dd72add9f48368be8a3a2cd33b",
           "b5f833dfc5d0eb71da397b4efa06ebeee9b431b690a47d6af40d77d8eabc557f",
           "27e91d0582f40168aa218303c76e184bc78fa7a5d105aad0cfbad8458b441067",
           "16d149d69e1f4202e7d5a703ca26edcc04070888cd59c2353bf4cc70406ab611"),
    "detect": ("PP-OCRv5_mobile_det_onnx", "e6f4fa85f00e168c862bc462aebca69eef9b3d3d",
               "a431985659dc921974177a95adcfbb90fd9e51989a5e04d70d0b75f597b6e61d", None, None),
}

def sha(data):
    return hashlib.sha256(data).hexdigest()

def get(url, expected):
    for attempt in range(3):
        try:
            with urllib.request.urlopen(url, timeout=90) as response:
                raw = response.read(50 * 1024 * 1024)
            if sha(raw) != expected:
                raise ValueError("Checksum mismatch: " + url.split("/resolve/")[0])
            return raw
        except OSError:
            if attempt == 2:
                raise
            time.sleep(2 ** attempt)

def models(verify_only=False, dest=DEST):
    dest.mkdir(parents=True, exist_ok=True)
    result = []
    for name, (repo, rev, weights, config, dictionary) in FILES.items():
        url = f"https://huggingface.co/PaddlePaddle/{repo}/resolve/{rev}/inference."
        for ext, digest in [("onnx", weights), ("json", dictionary)]:
            if not digest:
                continue
            path = dest / f"{name}.{ext}"
            if not path.is_file() or sha(path.read_bytes()) != digest:
                if verify_only:
                    raise ValueError("Missing or changed: " + path.name)
                if ext == "onnx":
                    data = get(url + "onnx", weights)
                else:
                    import yaml
                    chars = yaml.safe_load(get(url + "yml", config))["PostProcess"]["character_dict"]
                    data = json.dumps(chars, ensure_ascii=False, separators=(",", ":")).encode()
                if sha(data) != digest:
                    raise ValueError("Bad output: " + path.name)
                with tempfile.NamedTemporaryFile(dir=dest, delete=False) as temp:
                    temp.write(data)
                os.replace(temp.name, path)
            print("SHA256 OK", path.name)
            result.append(path)
    return result

if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--verify", action="store_true", help="Offline check only")
    models(parser.parse_args().verify)
