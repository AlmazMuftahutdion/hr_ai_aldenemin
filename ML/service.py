import json
import logging
import os
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer

import joblib
from model import ROOT
from report import full_report, lite_report

# Загружайте только собственный файл модели, joblib не безопасен для чужих файлов.
MODELS = {
    model_name: joblib.load(ROOT / ("vacancy_" + model_name + ".joblib"))
    for model_name in ("lite", "full")
}


class AnalysisRequestHandler(BaseHTTPRequestHandler):
    def reply(self, status, value):
        body = json.dumps(value, ensure_ascii=False).encode("utf-8")
        self.send_response(status)
        self.send_header("Content-Type", "application/json; charset=utf-8")
        self.send_header("Content-Length", str(len(body)))
        self.end_headers()
        self.wfile.write(body)

    def do_GET(self):
        if self.path == "/health":
            self.reply(200, {"status": "ok", "models": ["lite", "full"]})
        else:
            self.reply(404, {"error": "not found"})

    def do_POST(self):
        if self.path != "/analyze":
            return self.reply(404, {"error": "not found"})
        try:
            size = int(self.headers.get("Content-Length", "0"))
            if not 0 < size <= 500000:
                return self.reply(400, {"error": "invalid body size"})
            data = json.loads(self.rfile.read(size))
            description, skills = data["description"], data.get("skills", [])
            if (
                not isinstance(description, str)
                or len(description) > 60000
                or not isinstance(skills, list)
                or not all(isinstance(skill, str) for skill in skills)
            ):
                return self.reply(400, {"error": "invalid description or skills"})
            model_name = data.get("model", "lite")
            if model_name not in MODELS:
                return self.reply(400, {"error": "unknown model"})
            self.reply(
                200,
                (lite_report if model_name == "lite" else full_report)(
                    MODELS[model_name], description, skills
                ),
            )
        except (ValueError, TypeError, KeyError):
            self.reply(400, {"error": "invalid JSON"})
        except Exception:
            logging.exception("ML analysis failed")
            self.reply(500, {"error": "ML analysis failed; check ml.err.log"})


if __name__ == "__main__":
    bind = os.getenv("HR_ML_BIND", "127.0.0.1")
    print(f"HR ML listening on {bind}:5090", flush=True)
    ThreadingHTTPServer((bind, 5090), AnalysisRequestHandler).serve_forever()
