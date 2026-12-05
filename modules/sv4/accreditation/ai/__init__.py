"""Public AI entry point for the SV4-owned Accreditation module.

SAR check: cut a self-assessment report into AUN-QA criterion sections (rules) and extract claims (LLM, grounded).
Text extraction reuses the SV5 pipeline; prompts, rules and validation belong to SV4.
"""
from .request_guard import AccreditationRequestGuard
from .routes import router

__all__ = ["AccreditationRequestGuard", "router"]
