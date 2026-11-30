---
version: 1
slug: "frontend-src-features-lots-lots-tsx"
primary_target: "frontend/src/features/lots/lots.tsx"
related_targets: ["frontend/src/features/lots/lot-editor.tsx","route:/lo-hang"]
---

# Warehouse lot tracking

Warehouse operators use these screens to find a lot at its warehouse, assess its expiry, and trace the change to a posted document. Inventory permissions govern available links and actions.

## Direction contract

THESIS. Put lot identity and expiry first so an operator can locate a batch from its physical label.

OWN-WORLD. Reuse MiniErp’s pine shell, warm neutral workspace, white form surfaces, compact data table, and text-labeled expiry states.

STORY. Filter by lot, SKU, warehouse, or expiry, open the lot, and follow the posted receipt, issue, transfer, or count.

FIRST VIEWPORT. The header leads to one labeled filter form and one lot table. The narrow view keeps the lot code and expiry near the start and scopes horizontal movement to the table.

FORM. seed: none (pinned). The brief calls for “expiry warnings, filters/pagination” and “accessible mobile table details.”

FINISH. unreviewed and undocumented is unfinished; this build ends with the finish review, the verdict, DESIGN.md, and every shipping raster carrying its provenance
