#!/usr/bin/env bash
# Fetches the embedding model into a directory and verifies it, or verifies what is already there.
#
#   BE/scripts/fetch-embedding-model.sh <directory>
#
# The one place the model's URLs and hashes live outside MODEL.md
# (Expenses.Infrastructure/Embedding/MODEL.md), which explains them. The images, the test script and
# CI all call this rather than repeating them. A file already present with the right hash is not
# downloaded again, so a cached directory costs nothing. A file with the wrong hash is a failure,
# never something to use: the embedder would load it and produce plausible but wrong vectors.
set -euo pipefail

dir="${1:?usage: fetch-embedding-model.sh <directory>}"
revision=614241f622f53c4eeff9890bdc4f31cfecc418b3
base="https://huggingface.co/intfloat/multilingual-e5-small/resolve/${revision}/onnx"

files=(
  "model_qint8_avx512_vnni.onnx dd476dd0c2514e9b9be83aeb3853fac0763e0bdf4a71645407587d77c48a2d88"
  "sentencepiece.bpe.model cfc8146abe2a0488e9e2a0c56de7952f7c11ab059eca145a0a727afce0db2865"
)

mkdir -p "$dir"
for entry in "${files[@]}"; do
  read -r name sha <<<"$entry"
  target="$dir/$name"
  if [[ -f "$target" ]] && sha256sum "$target" | grep -q "^$sha"; then
    echo "embedding model: $name present"
    continue
  fi
  echo "embedding model: fetching $name"
  curl -fsSL --retry 3 -o "$target.partial" "$base/$name"
  if ! sha256sum "$target.partial" | grep -q "^$sha"; then
    echo "embedding model: $name does not match its pinned SHA-256" >&2
    rm -f "$target.partial"
    exit 1
  fi
  mv "$target.partial" "$target"
done
