#!/usr/bin/env python3
"""Multi-connection HTTP range downloader with resume (stdlib only)."""
import argparse
import hashlib
import os
import sys
import threading
import time
import urllib.request
from concurrent.futures import ThreadPoolExecutor, as_completed

UA = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 Chrome/130 Safari/537.36"


def make_opener():
    opener = urllib.request.build_opener()
    opener.addheaders = [("User-Agent", UA)]
    return opener


def fetch_range(opener, url, start, end, timeout=120, retries=8):
    last = None
    for attempt in range(retries):
        try:
            req = urllib.request.Request(url, headers={
                "User-Agent": UA,
                "Range": f"bytes={start}-{end}",
                "Accept-Encoding": "identity",
            })
            with opener.open(req, timeout=timeout) as resp:
                data = resp.read()
            if len(data) != end - start + 1:
                raise IOError(f"short read {len(data)} != {end - start + 1}")
            return data
        except Exception as e:  # noqa
            last = e
            time.sleep(min(2 ** attempt, 10))
    raise IOError(f"range {start}-{end} failed after {retries} tries: {last}")


def probe(opener, url):
    req = urllib.request.Request(url, headers={
        "User-Agent": UA,
        "Range": "bytes=0-0",
        "Accept-Encoding": "identity",
    })
    with opener.open(req, timeout=60) as resp:
        status = resp.status
        cr = resp.headers.get("Content-Range", "")
        cl = resp.headers.get("Content-Length", "")
        resp.read()
    if status == 206 and "/" in cr:
        total = int(cr.rsplit("/", 1)[1])
        return total, True
    if status == 200 and cl.isdigit():
        return int(cl), False
    raise IOError(f"cannot determine size (status={status}, Content-Range={cr!r}, Content-Length={cl!r})")


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--url", required=True)
    ap.add_argument("--out", required=True)
    ap.add_argument("--connections", type=int, default=16)
    ap.add_argument("--chunk-mb", type=float, default=8)
    ap.add_argument("--sha256", default="")
    ap.add_argument("--no-resume", action="store_true")
    args = ap.parse_args()

    out_path = os.path.abspath(args.out)
    part_path = out_path + ".part"
    done_path = out_path + ".done"
    os.makedirs(os.path.dirname(out_path), exist_ok=True)
    if os.path.exists(out_path) and os.path.getsize(out_path) > 0:
        print(f"already exists: {out_path} ({os.path.getsize(out_path)} bytes)", flush=True)
        return 0

    opener = make_opener()
    total, range_ok = probe(opener, args.url)
    print(f"size={total} bytes ({total / (1024 * 1024):.1f} MB) range={range_ok}", flush=True)

    if not range_ok or args.connections <= 1:
        print("server does not support range; single stream download", flush=True)
        req = urllib.request.Request(args.url, headers={"User-Agent": UA})
        h = hashlib.sha256()
        got = 0
        with opener.open(req, timeout=120) as resp, open(part_path, "wb") as f:
            while True:
                b = resp.read(1024 * 256)
                if not b:
                    break
                f.write(b)
                h.update(b)
                got += len(b)
                if got % (32 * 1024 * 1024) < 262144:
                    print(f"{got / total * 100:.1f}%", flush=True)
        if args.sha256 and h.hexdigest().lower() != args.sha256.lower():
            raise SystemExit("sha256 mismatch")
        os.replace(part_path, out_path)
        print("done", flush=True)
        return 0

    chunk_bytes = int(args.chunk_mb * 1024 * 1024)
    n_chunks = (total + chunk_bytes - 1) // chunk_bytes
    done = bytearray(n_chunks)
    if os.path.exists(done_path) and not args.no_resume:
        try:
            with open(done_path, "rb") as f:
                old = f.read()
            if len(old) == n_chunks and os.path.exists(part_path) and os.path.getsize(part_path) == total:
                done[:] = old
        except Exception:
            pass
    if not (os.path.exists(part_path) and os.path.getsize(part_path) == total and any(done)):
        with open(part_path, "wb") as f:
            f.truncate(total)
        done = bytearray(n_chunks)
        with open(done_path, "wb") as f:
            f.write(done)

    todo = [i for i in range(n_chunks) if not done[i]]
    if not todo:
        print("all chunks already downloaded", flush=True)
    else:
        lock = threading.Lock()
        fh = open(part_path, "r+b")
        done_count = n_chunks - len(todo)
        done_bytes = done_count * chunk_bytes
        start_time = time.time()
        last_report = start_time
        failed = []

        def worker(idx):
            start = idx * chunk_bytes
            end = min(total - 1, start + chunk_bytes - 1)
            data = fetch_range(opener, args.url, start, end)
            return idx, data

        with ThreadPoolExecutor(max_workers=args.connections) as ex:
            futs = [ex.submit(worker, i) for i in todo]
            for fut in as_completed(futs):
                try:
                    idx, data = fut.result()
                except Exception as e:
                    failed.append(str(e))
                    print(f"ERROR chunk: {e}", flush=True)
                    continue
                with lock:
                    fh.seek(idx * chunk_bytes)
                    fh.write(data)
                    fh.flush()
                    done[idx] = 1
                    with open(done_path, "wb") as df:
                        df.write(done)
                    done_count += 1
                    done_bytes += len(data)
                    now = time.time()
                    if now - last_report >= 5 or done_count == n_chunks:
                        elapsed = max(now - start_time, 0.001)
                        avg_speed = (done_bytes - (n_chunks - len(todo)) * chunk_bytes) / elapsed
                        print(
                            f"{done_bytes / total * 100:5.1f}%  {done_bytes / 1048576:8.1f}/{total / 1048576:.1f} MB  "
                            f"avg {avg_speed / 1048576:.2f} MB/s",
                            flush=True,
                        )
                        last_report = now
        fh.close()
        if failed:
            print(f"{len(failed)} chunk(s) failed; rerun to resume", flush=True)
            raise SystemExit(1)

    print("verifying...", flush=True)
    if args.sha256:
        h = hashlib.sha256()
        with open(part_path, "rb") as f:
            while True:
                b = f.read(1024 * 1024 * 8)
                if not b:
                    break
                h.update(b)
        got = h.hexdigest().lower()
        if got != args.sha256.lower():
            raise SystemExit(f"sha256 mismatch: {got} != {args.sha256.lower()}")
        print("sha256 OK", flush=True)
    os.replace(part_path, out_path)
    try:
        os.remove(done_path)
    except OSError:
        pass
    print(f"done: {out_path}", flush=True)
    return 0


if __name__ == "__main__":
    sys.exit(main())
