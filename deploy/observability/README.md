# Observability

Giai đoạn 1: Grafana + Loki + Prometheus. Giai đoạn 2: Tempo nhận OTLP từ Gateway và các service.

## Local

```bash
docker compose up -d tempo grafana
```

- Grafana: http://127.0.0.1:3000 (anonymous)
- Tempo query: http://127.0.0.1:3200
- OTLP gRPC: `127.0.0.1:4317`

Chạy API/Gateway với:

```bash
export OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:4317
```

## Kubernetes

```bash
helm repo add grafana https://grafana.github.io/helm-charts
helm repo add prometheus-community https://prometheus-community.github.io/helm-charts
helm upgrade --install kube-prometheus-stack prometheus-community/kube-prometheus-stack \
  -n observability --create-namespace -f kube-prometheus-stack-values.yaml
helm upgrade --install loki grafana/loki -n observability -f loki-values.yaml
helm upgrade --install tempo grafana/tempo -n observability -f tempo-values.yaml
```

Service xuất trace khi có `OTEL_EXPORTER_OTLP_ENDPOINT=http://tempo.observability.svc.cluster.local:4317`.
