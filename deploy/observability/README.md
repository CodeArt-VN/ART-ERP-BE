# Observability

Giai đoạn 1: Grafana + Loki + Prometheus. Giai đoạn 2: Tempo nhận OTLP từ Gateway và các service.

## Local

```bash
docker compose up -d tempo loki grafana
```

- Grafana: http://127.0.0.1:3000 (anonymous)
- Tempo query: http://127.0.0.1:3200
- OTLP gRPC: `127.0.0.1:4317`
- Loki: http://127.0.0.1:3100

Chạy API/Gateway với:

```bash
export OTEL_EXPORTER_OTLP_ENDPOINT=http://127.0.0.1:4317
export Loki__Endpoint=http://127.0.0.1:3100
```

## Loki

Mỗi service đẩy log theo batch qua HTTP vào Loki khi `Loki:Endpoint` có giá trị. Để trống thì chỉ ghi console.

- Label: `service_name`, `environment`, `level` (`info`, `warning`, `error`, ...).
- Structured metadata: `TenantId`, `TraceId`, `SpanId`.
- Tùy chọn: `Loki:MinimumLevel`, `Loki:BatchSizeLimit`, `Loki:QueueLimit`, `Loki:PeriodSeconds`, `Loki:Username`, `Loki:Password`.

```logql
{service_name="CA.PM", level="error"}
{service_name=~".+"} | TenantId="1"
{service_name=~".+"} | TraceId="<X-Trace-Id>"
{service_name=~".+"} | json | SourceContext="CA.DAL.ChangeLog"
```

Loki và Grafana trong compose là bản local, không có xác thực. Khi lên production cần giữ Loki trong mạng nội bộ và bật đăng nhập cho Grafana.

## Khi Loki ngừng

Log chưa gửi được sẽ lưu tạm vào `logs/<Service>/`. Service thử gửi lại tối đa mỗi 30 giây. Khi Loki nhận xong, file tạm bị xóa. Nếu service khởi động lại, log tạm còn trên đĩa vẫn được gửi tiếp.

- Chạy từ source thì thư mục là `ART-ERP-BE/logs`. Trong Docker compose, log tạm nằm ở volume `erp-logs`.
- Cấu hình: `Loki:SpoolDirectory`, `Loki:MaxSpoolMb` (mặc định 512), `Loki:MaxSpoolDays` (mặc định 7). Vượt giới hạn thì log cũ nhất bị bỏ.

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
