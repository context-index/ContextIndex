# Analytics Pipeline

Daily batch jobs that load the reporting warehouse. Each job rebuilds one partition and is idempotent, so a failed day can be
re-run safely.

```bash
python -m pipeline.runner --date 2026-03-02
```
