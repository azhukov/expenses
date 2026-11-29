# The reference toolchain in a pinned image, so the fixture never depends on the Python a machine
# happens to have. onnxruntime here must be the version the .NET embedder references: int8 kernels
# differ between runtime releases (see Expenses.Infrastructure/Embedding/MODEL.md).
FROM python:3.12.12-slim
RUN pip install --no-cache-dir --index-url https://download.pytorch.org/whl/cpu torch==2.14.1
COPY requirements.txt /ref/requirements.txt
RUN grep -v '^torch==' /ref/requirements.txt | pip install --no-cache-dir -r /dev/stdin
COPY reference.py strings.json /ref/
ENTRYPOINT ["python", "-I", "/ref/reference.py", "/model", "/out/reference-vectors.json"]
