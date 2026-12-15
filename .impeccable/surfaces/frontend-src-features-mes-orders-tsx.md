---
version: 1
slug: "frontend-src-features-mes-orders-tsx"
primary_target: "frontend/src/features/mes/orders.tsx"
related_targets: ["frontend/src/features/mes/order-detail.tsx","frontend/src/features/mes/quality.tsx","frontend/src/features/mes/trace.tsx","route:/san-xuat"]
---

# Production orders and quality

Mode: Operate. Planners release a fixed serial manifest, operators record assembly and packaging, and inspectors record QA outcomes and trace their sources.

## Direction contract

THESIS. Start with the production order, then identify the serial before showing the available station action.

OWN-WORLD. Use the incumbent MiniErp pine and neutral shell, compact operational tables, labeled native controls and text-based semantic states.

STORY. Find or create an order, select a serial, confirm the next permitted station, record the result, and check the persistent attempt history. A quality reviewer can follow a report cell to its events.

FIRST VIEWPORT. Order identity, release state and completed count precede the serial list. Selecting a row focuses the serial workspace, with its next action on screen. Narrow layouts keep the workspace in document flow and contain horizontal table scrolling.

FORM. seed: none (pinned). Standard operating forms and tables. The focused serial workspace is the signature interaction.

FINISH. Verify permissions and retry state alongside desktop and narrow views, then compare captures against the incumbent system.
