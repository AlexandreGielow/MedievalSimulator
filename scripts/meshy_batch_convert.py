#!/usr/bin/env python3
"""
Batch-convert local 2D building reference images in BuildingReferences/
into game-ready, low-poly .fbx models + textures using the Meshy API (v2).

Usage examples:
  # Dry run (no API calls):
  python scripts/meshy_batch_convert.py --dry-run

  # Test batch of 2 buildings (recommended first):
  $env:MESHY_API_KEY="msy_..."
  python scripts/meshy_batch_convert.py --only house_lv1,well

  # Full batch (skips keep_lv1 and anything already downloaded):
  python scripts/meshy_batch_convert.py --skip keep_lv1
"""

import argparse
import base64
import json
import os
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime, timezone
from pathlib import Path

API_BASE = "https://api.meshy.ai"
IMAGE_TO_3D_URL = f"{API_BASE}/openapi/v2/image-to-3d"
TASKS_V2_URL = f"{API_BASE}/openapi/v2/tasks"
REMESH_URL = f"{API_BASE}/openapi/v1/remesh"

SUPPORTED_EXTS = {".jpg", ".jpeg", ".png"}
HIGH_POLY_BUILDINGS = {"keep_lv2", "keep_lv3"}


def utc_now_iso() -> str:
    return datetime.now(timezone.utc).isoformat()


def encode_image_data_uri(image_path: Path) -> str:
    ext = image_path.suffix.lower()
    mime = "image/png" if ext == ".png" else "image/jpeg"
    raw = image_path.read_bytes()
    b64 = base64.b64encode(raw).decode("ascii")
    return f"data:{mime};base64,{b64}"


def api_request(method: str, url: str, api_key: str, payload: dict | None = None) -> dict:
    headers = {
        "Authorization": f"Bearer {api_key}",
        "Accept": "application/json",
    }
    data = None
    if payload is not None:
        headers["Content-Type"] = "application/json"
        data = json.dumps(payload).encode("utf-8")

    req = urllib.request.Request(url, data=data, headers=headers, method=method)
    try:
        with urllib.request.urlopen(req, timeout=120) as resp:
            body = resp.read().decode("utf-8")
            return json.loads(body) if body else {}
    except urllib.error.HTTPError as e:
        err_body = e.read().decode("utf-8", errors="replace")
        raise RuntimeError(f"HTTP {e.code} {e.reason} on {method} {url}: {err_body}") from e


def download_file(url: str, dest: Path) -> int:
    dest.parent.mkdir(parents=True, exist_ok=True)
    req = urllib.request.Request(url, headers={"User-Agent": "MedievalSimulator-MeshyBatch/1.0"})
    with urllib.request.urlopen(req, timeout=180) as resp:
        data = resp.read()
        dest.write_bytes(data)
        return len(data)


def poll_task(url: str, api_key: str, label: str, poll_interval: int, timeout_sec: int = 1800) -> dict:
    start = time.monotonic()
    last_status = None
    while True:
        task = api_request("GET", url, api_key)
        status = task.get("status", "UNKNOWN")
        progress = task.get("progress", 0)
        if status != last_status or progress in (0, 25, 50, 75, 100):
            print(f"    [{label}] status={status} progress={progress}%", flush=True)
            last_status = status

        if status == "SUCCEEDED":
            return task
        if status in ("FAILED", "CANCELED", "EXPIRED"):
            err = task.get("task_error") or task.get("message") or ""
            raise RuntimeError(f"{label} ended with status={status}: {err}")

        if time.monotonic() - start > timeout_sec:
            raise TimeoutError(f"{label} timed out after {timeout_sec}s (last status={status}).")

        time.sleep(poll_interval)


def has_existing_fbx(building_dir: Path) -> bool:
    return building_dir.exists() and any(building_dir.glob("*.fbx"))


def load_manifest(manifest_path: Path) -> dict:
    if manifest_path.exists():
        try:
            return json.loads(manifest_path.read_text(encoding="utf-8"))
        except Exception:
            pass
    return {"created_at": utc_now_iso(), "updated_at": utc_now_iso(), "buildings": {}}


def save_manifest(manifest_path: Path, manifest: dict) -> None:
    manifest["updated_at"] = utc_now_iso()
    manifest_path.parent.mkdir(parents=True, exist_ok=True)
    manifest_path.write_text(json.dumps(manifest, indent=2), encoding="utf-8")


def download_remesh_outputs(remesh_task: dict, building_name: str, building_dir: Path) -> list[str]:
    downloaded: list[str] = []

    model_urls = remesh_task.get("model_urls") or (remesh_task.get("output") or {}).get("model_urls") or {}
    fbx_url = model_urls.get("fbx")
    if fbx_url:
        fbx_path = building_dir / f"{building_name}.fbx"
        size = download_file(fbx_url, fbx_path)
        print(f"    [DOWNLOAD] {fbx_path.as_posix()} ({size:,} bytes)", flush=True)
        downloaded.append(fbx_path.as_posix())
    else:
        print(f"    [WARN] No 'fbx' URL returned in model_urls: {list(model_urls.keys())}", flush=True)

    # Meshy returns texture_urls as a list of dicts (one per material), e.g. [{"base_color": ..., "normal": ...}]
    tex_list = remesh_task.get("texture_urls") or (remesh_task.get("output") or {}).get("texture_urls") or []
    for idx, tex_dict in enumerate(tex_list):
        if not isinstance(tex_dict, dict):
            continue
        suffix = f"_{idx}" if len(tex_list) > 1 else ""
        for map_name, map_url in tex_dict.items():
            if not map_url:
                continue
            ext = ".png"
            lower_url = map_url.lower().split("?")[0]
            if lower_url.endswith(".jpg") or lower_url.endswith(".jpeg"):
                ext = ".jpg"
            tex_path = building_dir / f"{building_name}{suffix}_{map_name}{ext}"
            size = download_file(map_url, tex_path)
            print(f"    [DOWNLOAD] {tex_path.as_posix()} ({size:,} bytes)", flush=True)
            downloaded.append(tex_path.as_posix())

    return downloaded


def process_building(
    image_path: Path,
    out_dir: Path,
    api_key: str,
    poll_interval: int,
    dry_run: bool,
    manifest: dict,
    manifest_path: Path,
) -> None:
    name = image_path.stem
    building_dir = out_dir / name
    target_polycount = 10000 if name.lower() in HIGH_POLY_BUILDINGS else 5000

    if has_existing_fbx(building_dir):
        print(f"[SKIP] {name}: already has .fbx in {building_dir.as_posix()}", flush=True)
        return

    print(f"\n=== {name} (source={image_path.name}, target_polycount={target_polycount}) ===", flush=True)
    if dry_run:
        print(f"  [DRY-RUN] Would POST {IMAGE_TO_3D_URL} (meshy-7.5, 2k, texture=meshy-7)")
        print(f"  [DRY-RUN] Would POST {REMESH_URL} (target_polycount={target_polycount}, triangle, origin_at=bottom)")
        print(f"  [DRY-RUN] Would save outputs to {building_dir.as_posix()}/")
        return

    entry = manifest["buildings"].get(name, {})
    entry.update({
        "source_image": image_path.as_posix(),
        "target_polycount": target_polycount,
        "started_at": utc_now_iso(),
    })

    # Step A: Image to 3D (v2)
    i2d_task_id = entry.get("image_to_3d_task_id")
    if not i2d_task_id:
        data_uri = encode_image_data_uri(image_path)
        payload = {
            "image_url": data_uri,
            "ai_model": "meshy-7.5",
            "geometry_resolution": "2k",
            "should_texture": True,
            "texture_model": "meshy-7",
        }
        print(f"  [Step A] Submitting Image-to-3D (v2)...", flush=True)
        resp = api_request("POST", IMAGE_TO_3D_URL, api_key, payload)
        i2d_task_id = resp.get("id") or resp.get("result")
        if not i2d_task_id:
            raise RuntimeError(f"Image-to-3D response missing task ID: {resp}")
        entry["image_to_3d_task_id"] = i2d_task_id
        manifest["buildings"][name] = entry
        save_manifest(manifest_path, manifest)
        print(f"  [Step A] task_id={i2d_task_id}", flush=True)
    else:
        print(f"  [Step A] Resuming existing task_id={i2d_task_id}", flush=True)

    i2d_task = poll_task(f"{TASKS_V2_URL}/{i2d_task_id}", api_key, f"{name}:i2d", poll_interval)
    entry["image_to_3d_status"] = i2d_task.get("status")
    if "consumed_credits" in i2d_task:
        entry["image_to_3d_credits"] = i2d_task.get("consumed_credits")
    manifest["buildings"][name] = entry
    save_manifest(manifest_path, manifest)

    # Step B: Low-Poly Remesh (v1)
    remesh_task_id = entry.get("remesh_task_id")
    if not remesh_task_id:
        remesh_payload = {
            "input_task_id": i2d_task_id,
            "target_polycount": target_polycount,
            "topology": "triangle",
            "origin_at": "bottom",
            "target_formats": ["fbx"],
        }
        print(f"  [Step B] Submitting Remesh (target={target_polycount}, triangle, bottom origin)...", flush=True)
        resp = api_request("POST", REMESH_URL, api_key, remesh_payload)
        remesh_task_id = resp.get("id") or resp.get("result")
        if not remesh_task_id:
            raise RuntimeError(f"Remesh response missing task ID: {resp}")
        entry["remesh_task_id"] = remesh_task_id
        manifest["buildings"][name] = entry
        save_manifest(manifest_path, manifest)
        print(f"  [Step B] remesh_task_id={remesh_task_id}", flush=True)
    else:
        print(f"  [Step B] Resuming existing remesh_task_id={remesh_task_id}", flush=True)

    remesh_task = poll_task(f"{REMESH_URL}/{remesh_task_id}", api_key, f"{name}:remesh", poll_interval)
    entry["remesh_status"] = remesh_task.get("status")
    if "consumed_credits" in remesh_task:
        entry["remesh_credits"] = remesh_task.get("consumed_credits")

    files = download_remesh_outputs(remesh_task, name, building_dir)
    entry["files"] = files
    entry["completed_at"] = utc_now_iso()
    manifest["buildings"][name] = entry
    save_manifest(manifest_path, manifest)
    print(f"  [DONE] {name} -> {len(files)} file(s) saved.", flush=True)


def main() -> int:
    parser = argparse.ArgumentParser(description="Batch-convert BuildingReferences/ images to 3D FBX via Meshy API v2.")
    parser.add_argument("--refs-dir", default="BuildingReferences", help="Input folder containing .jpg/.png references.")
    parser.add_argument("--out-dir", default="BuildingModels3D", help="Output folder for .fbx models and manifest.json.")
    parser.add_argument("--only", default="", help="Comma-separated building names to process (e.g. house_lv1,well).")
    parser.add_argument("--skip", default="keep_lv1", help="Comma-separated building names to skip (default: keep_lv1).")
    parser.add_argument("--poll-interval", type=int, default=10, help="Seconds between API status polls.")
    parser.add_argument("--dry-run", action="store_true", help="Print planned requests without calling the Meshy API.")
    args = parser.parse_args()

    refs_dir = Path(args.refs_dir)
    out_dir = Path(args.out_dir)
    manifest_path = out_dir / "manifest.json"

    if not refs_dir.exists():
        print(f"[ERROR] References directory not found: {refs_dir}", file=sys.stderr)
        return 1

    api_key = os.environ.get("MESHY_API_KEY", "").strip()
    if not api_key and not args.dry_run:
        print("[ERROR] MESHY_API_KEY environment variable is not set.", file=sys.stderr)
        return 1

    only_set = {s.strip().lower() for s in args.only.split(",") if s.strip()}
    skip_set = {s.strip().lower() for s in args.skip.split(",") if s.strip()}

    images = sorted(
        p for p in refs_dir.iterdir()
        if p.is_file() and p.suffix.lower() in SUPPORTED_EXTS
    )

    selected = []
    for img in images:
        stem = img.stem.lower()
        if only_set and stem not in only_set:
            continue
        if stem in skip_set:
            print(f"[SKIP] {img.stem} (in --skip list)")
            continue
        selected.append(img)

    if not selected:
        print("No matching images to process.")
        return 0

    print(f"Found {len(selected)} building(s) to process: {', '.join(p.stem for p in selected)}")
    manifest = load_manifest(manifest_path)

    for img in selected:
        try:
            process_building(img, out_dir, api_key, args.poll_interval, args.dry_run, manifest, manifest_path)
        except Exception as exc:
            print(f"  [ERROR] {img.stem} failed: {exc}", file=sys.stderr, flush=True)
            if not args.dry_run:
                entry = manifest["buildings"].get(img.stem, {})
                entry["error"] = str(exc)
                entry["failed_at"] = utc_now_iso()
                manifest["buildings"][img.stem] = entry
                save_manifest(manifest_path, manifest)

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
