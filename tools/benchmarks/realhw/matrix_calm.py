# Copyright (c) 2026 Husam Ebish. Part of ContextIndex.
# Licensed under the ContextIndex Source Available License (CISAL) 1.0. See LICENSE.md.
# SPDX-FileCopyrightText: 2026 Husam Ebish
# SPDX-License-Identifier: LicenseRef-ContextIndex-SAL-1.0
"""The calm-machine check: measurements on a busy machine are noise, so a run refuses to start above 10 % CPU load.

The load is the mean over a sampling window. --force starts anyway and the report records that it did. On a laptop the report records
whether it runs on AC power (a battery run is slower and throttles); power never blocks.
"""
from dataclasses import asdict, dataclass, field

THRESHOLD_PERCENT = 10.0
WINDOW_SECONDS = 10
SAMPLE_SECONDS = 1


class MachineBusy(Exception):
    def __init__(self, report):
        super().__init__(f"The machine is not calm: CPU load {report.mean_percent:.1f} % over {len(report.samples)} samples "
                         f"(limit {report.threshold_percent:.0f} %). Close other work or run with --force.")
        self.report = report


@dataclass
class CalmReport:
    samples: list
    mean_percent: float
    max_percent: float
    threshold_percent: float
    calm: bool
    forced: bool = False
    battery: bool = False
    ac_power: bool | None = None  # None on a machine without a battery
    warnings: list = field(default_factory=list)

    def to_dict(self):
        return asdict(self)


def psutil_sampler(seconds):
    import psutil
    return psutil.cpu_percent(interval=seconds)


def psutil_power():
    """(has_battery, on_ac)."""
    import psutil
    try:
        battery = psutil.sensors_battery()
    except (AttributeError, OSError):
        battery = None
    return (battery is not None, None if battery is None else bool(battery.power_plugged))


def check_calm(sampler=psutil_sampler, power=psutil_power, window=WINDOW_SECONDS, interval=SAMPLE_SECONDS, threshold=THRESHOLD_PERCENT,
               force=False):
    """Sample the CPU load for the window. sampler(seconds) blocks for that long and returns the load in percent; tests inject a fake."""
    count = max(1, round(window / interval))
    samples = [float(sampler(interval)) for _ in range(count)]
    mean = sum(samples) / len(samples)
    battery, on_ac = power()
    report = CalmReport(samples=[round(s, 1) for s in samples], mean_percent=round(mean, 1), max_percent=round(max(samples), 1),
                        threshold_percent=threshold, calm=mean <= threshold, battery=battery, ac_power=on_ac)
    if battery and on_ac is False:
        report.warnings.append("laptop on battery: plug in AC power, the results are throttled otherwise")
    if not report.calm:
        if not force:
            raise MachineBusy(report)
        report.forced = True
        report.warnings.append(f"started with --force although the CPU load was {report.mean_percent} %")
    return report
