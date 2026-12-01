<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Analytics Pipeline

Daily batch jobs that load the reporting warehouse. Each job rebuilds one partition and is idempotent, so a failed day can be
re-run safely.

```bash
python -m pipeline.runner --date 2026-03-02
```
