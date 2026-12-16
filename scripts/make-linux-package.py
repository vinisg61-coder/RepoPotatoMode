#!/usr/bin/env python3
"""Gera o pacote Linux/Steam Deck (tar.gz + instalador autoextraivel .run) do Repo Potato Mode."""
from __future__ import annotations

import argparse
import base64
import gzip
import io
import os
import stat
import tarfile
from pathlib import Path


def add_bytes(tar: tarfile.TarFile, arcname: str, data: bytes, mode: int) -> None:
    info = tarfile.TarInfo(arcname)
    info.size = len(data)
    info.mode = mode
    info.uid = 0
    info.gid = 0
    info.uname = "root"
    info.gname = "root"
    info.mtime = 1797379200  # 2026-12-16 UTC, data fixa para builds reproduzíveis
    tar.addfile(info, io.BytesIO(data))


def add_dir(tar: tarfile.TarFile, arcname: str) -> None:
    info = tarfile.TarInfo(arcname)
    info.type = tarfile.DIRTYPE
    info.mode = 0o755
    info.uid = 0
    info.gid = 0
    info.uname = "root"
    info.gname = "root"
    info.mtime = 1797379200
    tar.addfile(info)


def add_file(tar: tarfile.TarFile, arcname: str, source: Path, mode: int = 0o644) -> None:
    add_bytes(tar, arcname, source.read_bytes(), mode)


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("--payload", required=True, help="Pasta com BepInEx extraído + RepoPotatoMode.dll")
    parser.add_argument("--plugin", required=True, help="DLL compilada do plugin")
    parser.add_argument("--version", required=True)
    parser.add_argument("--output", required=True, help="Pasta de saída (ex.: docs/downloads)")
    parser.add_argument("--repo-root", default=".", help="Raiz do repositório")
    args = parser.parse_args()

    payload = Path(args.payload).resolve()
    plugin = Path(args.plugin).resolve()
    repo = Path(args.repo_root).resolve()
    output = Path(args.output).resolve()
    output.mkdir(parents=True, exist_ok=True)

    base = f"RepoPotatoMode-Linux-x64"
    root_dir = f"{base}-{args.version}"
    tar_name = f"{root_dir}.tar.gz"
    run_name = f"{root_dir}.run"

    # Monta o tar.gz em memória com permissões POSIX corretas (install.sh 0755).
    tar_buffer = io.BytesIO()
    gzip_file = gzip.GzipFile(fileobj=tar_buffer, mode="wb", compresslevel=9, mtime=0, filename="")
    with tarfile.open(fileobj=gzip_file, mode="w", format=tarfile.GNU_FORMAT) as tar:
        add_dir(tar, root_dir)
        add_file(tar, f"{root_dir}/install.sh", repo / "linux" / "install.sh", 0o755)
        add_file(tar, f"{root_dir}/README-LINUX.md", repo / "linux" / "README-LINUX.md")
        add_file(tar, f"{root_dir}/LICENSE", repo / "LICENSE")
        add_file(tar, f"{root_dir}/THIRD-PARTY-NOTICES.md", repo / "THIRD-PARTY-NOTICES.md")
        add_file(tar, f"{root_dir}/third_party/BepInEx-LICENSE.txt", repo / "third_party" / "BepInEx-LICENSE.txt")
        add_file(tar, f"{root_dir}/RepoPotatoMode.dll", plugin)

        add_dir(tar, f"{root_dir}/bepinex")
        for path in sorted(payload.rglob("*")):
            rel = path.relative_to(payload)
            if rel.name == "RepoPotatoMode.dll" and len(rel.parts) == 1:
                continue
            if path.is_dir():
                add_dir(tar, f"{root_dir}/bepinex/{rel.as_posix()}")
            elif path.is_file():
                add_file(tar, f"{root_dir}/bepinex/{rel.as_posix()}", path)

    gzip_file.close()
    tar_bytes = tar_buffer.getvalue()
    tar_path = output / tar_name
    tar_path.write_bytes(tar_bytes)

    # Instalador autoextraível: script bash + tar.gz em base64.
    header_template = f"""#!/usr/bin/env bash
# Repo Potato Mode {args.version} - instalador Linux / Steam Deck (R.E.P.O. via Proton)
# Arquivo unico autoextraivel: execute com  chmod +x {run_name} && ./{run_name}
set -euo pipefail

TMPDIR="$(mktemp -d "${{TMPDIR:-/tmp}}/repopotato.XXXXXX")"
cleanup() {{ rm -rf "$TMPDIR"; }}
trap cleanup EXIT

PAYLOAD_LINE=__PAYLOAD_LINE__
tail -n +"$PAYLOAD_LINE" "$0" | base64 -d | tar -xzf - -C "$TMPDIR"

bash "$TMPDIR/{root_dir}/install.sh" "$@"
exit 0
"""
    header_lines = header_template.replace("__PAYLOAD_LINE__", "0").count("\n")
    payload_line = header_lines + 1
    header = header_template.replace("__PAYLOAD_LINE__", str(payload_line)).encode("utf-8")
    encoded = base64.encodebytes(tar_bytes)
    run_path = output / run_name
    run_path.write_bytes(header + encoded)

    print(f"OK {tar_path} ({tar_path.stat().st_size} bytes)")
    print(f"OK {run_path} ({run_path.stat().st_size} bytes)")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
