"""SV4 AI configuration. Secrets and the default model come from the same environment as SV5."""
import os

from modules.sv5.knowledge.ai import settings as shared

SERVICE_KEY = shared.SERVICE_KEY
API_KEY = shared.API_KEY
# Claim extraction model; defaults to the chat model the deployment already configures.
MODEL = os.getenv("SAR_CLAIM_MODEL", "").strip() or shared.CHAT_MODEL
# OpenAI-compatible endpoint. Overridable so tests can point at a local fake provider.
LLM_BASE_URL = (os.getenv("LLM_BASE_URL", "").strip() or "https://api.openai.com/v1").rstrip("/")
# Knowledge base index (SV4 ingestion): the same EMBEDDING_MODEL the SV5 search embeds questions with.
EMBEDDING_MODEL = shared.MODEL
