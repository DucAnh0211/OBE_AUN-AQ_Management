"""Reject unauthorized or oversized calls to /internal/accreditation before the multipart body is parsed."""
import hmac

from starlette.responses import JSONResponse

from . import settings

PREFIX = "/internal/accreditation"
LIMIT = 21 * 1024 * 1024


class _TooLarge(Exception):
    pass


class AccreditationRequestGuard:
    def __init__(self, app):
        self.app = app

    async def __call__(self, scope, receive, send):
        if scope["type"] != "http" or not scope["path"].startswith(PREFIX):
            return await self.app(scope, receive, send)
        headers = dict(scope["headers"])
        if len(settings.SERVICE_KEY) < 32:
            return await JSONResponse({"detail": "Python service chưa cấu hình AI_SERVICE_KEY."}, status_code=503)(scope, receive, send)
        if not hmac.compare_digest(headers.get(b"x-service-key", b""), settings.SERVICE_KEY.encode()):
            return await JSONResponse({"detail": "Service key không hợp lệ."}, status_code=401)(scope, receive, send)
        try:
            if int(headers.get(b"content-length", b"0")) > LIMIT:
                raise _TooLarge()
        except ValueError:
            return await JSONResponse({"detail": "Content-Length không hợp lệ."}, status_code=400)(scope, receive, send)
        except _TooLarge:
            return await JSONResponse({"detail": "File vượt giới hạn 20 MB."}, status_code=413)(scope, receive, send)
        received = 0

        async def bounded_receive():
            nonlocal received
            message = await receive()
            received += len(message.get("body", b""))
            if received > LIMIT:
                raise _TooLarge()
            return message

        try:
            await self.app(scope, bounded_receive, send)
        except _TooLarge:
            await JSONResponse({"detail": "File vượt giới hạn 20 MB."}, status_code=413)(scope, receive, send)
