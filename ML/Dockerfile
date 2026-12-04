FROM python:3.13-slim
WORKDIR /app
COPY requirements-runtime.txt ./
RUN pip install --no-cache-dir -r requirements-runtime.txt
COPY service.py model.py report.py vacancy_lite.joblib vacancy_full.joblib ./
RUN useradd --system --uid 10001 --home /app hrml && chown -R hrml:hrml /app
USER hrml
EXPOSE 5090
CMD ["python", "-u", "service.py"]
