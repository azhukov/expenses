"""Reference outputs for the in-process embedder (D9 of add-semantic-expense-search).

The .NET embedder has to reproduce, for the same text, the token ids the model's own tokenizer
produces and the vectors the model produces. This script is that source of truth. It writes, for
every string in strings.json, in both the form a receipt prints and the normalised form the ledger
embeds (D2):

  ids      token ids from the Hugging Face tokenizer at the pinned revision
  onnx     the vector from the shipped int8 ONNX file, fed those ids: what .NET must match to 1e-4
  fp32     the vector from sentence-transformers at full precision: what quantisation costs

Run it in the pinned image, never in whatever Python a machine has. onnxruntime must be the version
the .NET embedder references, because int8 kernels differ between releases:

  docker build -t expenses-embedding-reference BE/scripts/embedding-reference
  docker run --rm -v <dir with the model files>:/model:ro
             -v <repo>/BE/tests/Expenses.Integration.Tests/Embedding:/out
             expenses-embedding-reference

The output is deterministic, so running the script twice gives byte-identical files.
"""

import json
import sys
import unicodedata
from pathlib import Path

import numpy as np
import onnxruntime
from sentence_transformers import SentenceTransformer
from transformers import AutoTokenizer

MODEL = "intfloat/multilingual-e5-small"
REVISION = "614241f622f53c4eeff9890bdc4f31cfecc418b3"
ONNX_FILE = "model_qint8_avx512_vnni.onnx"
DECIMALS = 6


def normalise(text: str) -> str:
    # Mirrors the SQL key: lower(unaccent(text)) with whitespace collapsed. PostgreSQL's unaccent
    # maps đ to d, which NFKD decomposition alone does not, so it is handled explicitly.
    text = text.replace("đ", "d").replace("Đ", "D")
    stripped = "".join(c for c in unicodedata.normalize("NFKD", text) if not unicodedata.combining(c))
    return " ".join(stripped.lower().split())


def onnx_vector(session: onnxruntime.InferenceSession, ids: list[int]) -> np.ndarray:
    input_ids = np.array([ids], dtype=np.int64)
    mask = np.ones_like(input_ids)
    feeds = {"input_ids": input_ids, "attention_mask": mask}
    if any(i.name == "token_type_ids" for i in session.get_inputs()):
        feeds["token_type_ids"] = np.zeros_like(input_ids)
    hidden = session.run(None, feeds)[0][0]
    pooled = hidden.mean(axis=0)
    return pooled / np.linalg.norm(pooled)


def main() -> None:
    model_dir, output = Path(sys.argv[1]), Path(sys.argv[2])
    strings = json.loads((Path(__file__).parent / "strings.json").read_text(encoding="utf-8"))

    tokenizer = AutoTokenizer.from_pretrained(MODEL, revision=REVISION)
    fp32 = SentenceTransformer(MODEL, revision=REVISION, device="cpu")
    options = onnxruntime.SessionOptions()
    options.intra_op_num_threads = 1
    session = onnxruntime.InferenceSession(str(model_dir / ONNX_FILE), options)

    cases = []
    for side, source, prefix in (("passage", "passages", "passage: "), ("query", "queries", "query: ")):
        for original in strings[source]:
            for form, text in (("printed", original), ("normalised", normalise(original))):
                prefixed = prefix + text
                ids = tokenizer(prefixed, truncation=True, max_length=512)["input_ids"]
                full = fp32.encode(prefixed, normalize_embeddings=True)
                cases.append({
                    "side": side,
                    "form": form,
                    "text": text,
                    "input": prefixed,
                    "ids": ids,
                    "onnx": [round(float(v), DECIMALS) for v in onnx_vector(session, ids)],
                    "fp32": [round(float(v), DECIMALS) for v in full],
                })

    document = {"model": MODEL, "revision": REVISION, "onnx": ONNX_FILE, "cases": cases}
    output.parent.mkdir(parents=True, exist_ok=True)
    output.write_text(json.dumps(document, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


if __name__ == "__main__":
    main()
