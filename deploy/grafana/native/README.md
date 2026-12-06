<!-- Copyright (c) 2026 Husam Ebish. Part of ContextIndex. -->
<!-- Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md. -->
<!-- SPDX-FileCopyrightText: 2026 Husam Ebish -->
<!-- SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0 -->
# Grafana OSS · Windows x64

```powershell
# ContextIndex repository
.\deploy\grafana\native\install.ps1 -Root "$env:LOCALAPPDATA\ContextIndex-grafana"
.\deploy\grafana\native\start.ps1 -Root "$env:LOCALAPPDATA\ContextIndex-grafana"
```

| | ContextIndex |
|---|---|
| English | Under Administration → Observability, enable export, metrics, traces and logs. Select gRPC, enter the endpoint below and set the interval to 10 seconds. Set the minimum log level to Information to include successful security events. Test the connection and save. |
| العربية | في «الإدارة ← إمكانية الرصد»، فعّل التصدير والمقاييس والتتبّع والسجلات. اختر gRPC وأدخل عنوان نقطة النهاية أدناه واضبط الفاصل على 10 ثوانٍ. اختر مستوى المعلومات لتسجيل أحداث الأمان الناجحة. اختبر الاتصال ثم احفظ الإعدادات. |
| Deutsch | Aktiviere unter Verwaltung → Observability den Export sowie Metriken, Traces und Protokolle. Wähle gRPC, gib den Endpunkt unten ein und stelle das Intervall auf 10 Sekunden. Wähle für erfolgreiche Sicherheitsereignisse die Protokollstufe Information. Teste die Verbindung und speichere die Einstellungen. |
| Ελληνικά | Στη Διαχείριση → Παρατηρησιμότητα, ενεργοποίησε την εξαγωγή μετρικών, ιχνών και αρχείων καταγραφής. Επίλεξε gRPC, συμπλήρωσε το παρακάτω τελικό σημείο και όρισε διάστημα 10 δευτερολέπτων. Για να καταγράφονται τα επιτυχή συμβάντα ασφαλείας, όρισε ως ελάχιστο επίπεδο το Information. Δοκίμασε τη σύνδεση και αποθήκευσε τις ρυθμίσεις. |
| Español | En Administración → Observabilidad, activa la exportación, las métricas, las trazas y los registros. Selecciona gRPC, introduce la dirección de abajo y fija el intervalo en 10 segundos. Selecciona el nivel mínimo Información para incluir los eventos de seguridad satisfactorios. Prueba la conexión y guarda los cambios. |
| Français | Dans Administration → Observabilité, active l’exportation des métriques, des traces et des journaux. Choisis gRPC, saisis l’adresse ci-dessous et règle l’intervalle sur 10 secondes. Choisis le niveau minimal Information pour inclure les événements de sécurité réussis. Teste la connexion et enregistre les réglages. |
| Italiano | In Amministrazione → Osservabilità, attiva l’esportazione di metriche, tracce e log. Seleziona gRPC, inserisci l’endpoint indicato sotto e imposta un intervallo di 10 secondi. Scegli il livello minimo Informazioni per includere gli eventi di sicurezza riusciti. Verifica la connessione e salva. |
| Português | Em Administração → Observabilidade, ativa a exportação de métricas, rastreios e registos. Seleciona gRPC, introduz o endereço abaixo e define o intervalo de 10 segundos. Seleciona Informação como nível mínimo para incluir os eventos de segurança bem-sucedidos. Testa a ligação e guarda as definições. |
| Türkçe | Yönetim → Gözlemlenebilirlik bölümünde dışa aktarımı, metrikleri, izleri ve günlükleri etkinleştirin. gRPC’yi seçin, aşağıdaki uç noktayı girin ve aralığı 10 saniyeye ayarlayın. Başarılı güvenlik olaylarını kaydetmek için en düşük günlük düzeyini Bilgi olarak seçin. Bağlantıyı sınayın ve ayarları kaydedin. |

| | URL |
|---|---|
| OTLP/gRPC | `http://127.0.0.1:14317` |
| OTLP/HTTP | `http://127.0.0.1:14318` |
| Grafana | <http://127.0.0.1:19300/d/contextindex-overview> |

```powershell
.\deploy\grafana\native\stop.ps1 -Root "$env:LOCALAPPDATA\ContextIndex-grafana"
```