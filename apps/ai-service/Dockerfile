FROM python:3.12-slim

ENV PYTHONDONTWRITEBYTECODE=1 \
    PYTHONUNBUFFERED=1

WORKDIR /app

RUN apt-get update \
    && apt-get install --yes --no-install-recommends tesseract-ocr tesseract-ocr-vie tesseract-ocr-eng \
    && rm -rf /var/lib/apt/lists/*

COPY apps/ai-service/requirements.txt ./requirements.txt
RUN pip install \
    --no-cache-dir \
    --retries 5 \
    --timeout 120 \
    --requirement requirements.txt

COPY apps/ai-service/app/ ./app/
COPY modules/sv5/knowledge/ai/ ./modules/sv5/knowledge/ai/
COPY modules/sv4/accreditation/ai/ ./modules/sv4/accreditation/ai/

RUN useradd --create-home --uid 10001 appuser \
    && chown -R appuser:appuser /app

USER appuser

EXPOSE 8000

HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=6 \
    CMD python -c "import urllib.request; urllib.request.urlopen('http://127.0.0.1:8000/health', timeout=3)" || exit 1

CMD ["uvicorn", "app.main:app", "--host", "0.0.0.0", "--port", "8000"]
