# Product add-ons (tùy chọn thêm) — APPROVED 2026-10-23 (all ★ + changes below) — **v1 COMPLETE (s15r: phases 1–3 + packaging)**

**User changes (2026-10-23)**: (1) some add-ons need **stock** (gift wrap, ribbon…): an add-on may be linked to a stock
item ("vật tư"), consumed per charge; (2) an add-on may cost **0**.
Defaults chosen for the stock link (follow the gift pattern, decision 10; tell the user): material out of stock → the
add-on cannot be selected (placement re-checks, 400 if it ran out); material is reserved at placement from the warehouse
that ships the item, sold when shipped, released on cancellation; a returned item does not put used material back in
stock (it was consumed), an unshipped cancellation does.

Backlog item from `category-option-templates.md` §6b (user 2026-10-21): things a customer may add to an item without it
being a different variant — engraving, gift wrap, greeting card, extended warranty, installation. No own SKU or stock;
they add a price and/or a note to the order line. Recommendations are marked ★.

**User decision (2026-10-23): v1 = one add-on set per order line** — the same variant cannot appear twice with different
add-ons (cart, checkout and order identify a line by its variant; changing that is a separate, larger refactor).
**Phase 1 done (s15r, 2026-10-23)**: definitions, Admin CRUD, exclusions, public list — code in `Modules/Catalogs/AddOns/` (guide §4.13). **Phase 2 done (s15r)**: cart / buy-now / checkout selection, totals, order snapshot, material stock, invoice lines. Next: phase 3 (packing, returns, loyalty earning); open user question on add-on packaging (D10) — `project-recovery.md` E0 item 2ac.

## How it would fit the existing code (proposal)
- Catalog: `ProductAddOns` defined per **product** or per **category** (Admin CRUD), each with name, price, input type,
  pricing basis, flags below, active, sort order.
- Cart / buy-now / checkout: the customer picks add-ons per line; `CheckoutPricing` adds the add-on amount (one place);
  the same variant with different add-on choices becomes separate cart lines.
- Order: `OrderItemAddOns` snapshot (name, price, quantity, customer text) — later price changes do not touch old orders.
- Packing: the warehouse sees add-ons and the customer's text on the packing list.
- Refunds / invoices / loyalty / statistics follow the paid amount, as today.

## Decisions
| # | Decision | Options | ★ Recommendation |
|---|---|---|---|
| D1 | Model | (a) add-on attached to an order line; (b) a separate "service" product added to the cart | ★ (a): it stays tied to the item, can carry the engraving text |
| D2 | Where defined | product only / category only / both | ★ both: a product shows its own add-ons + its category's; Admin can turn a category add-on off for one product |
| D3 | Input type | none (tick box) / short text (max length) / choice list (each choice may have its own price) | ★ all three |
| D4 | Charged per | per unit (engrave every item) / per line (one gift wrap for the line) | ★ Admin chooses per add-on |
| D5 | Promotions & vouchers on add-ons | discount add-ons too / product price only | ★ product price only: add-ons are always full price (simpler, no margin surprise) |
| D6 | Loyalty points on add-ons | earn + pay with points on add-ons / products only | ★ count add-ons as goods: they earn points and can be paid with points (they are cash the customer pays) |
| D7 | Refund when the item is returned | refund the add-on with the item / never | ★ refund with the item, except add-ons Admin marks **non-refundable** (e.g. engraving already done) — **superseded 2026-10-23 by business rule 37**: no automatic add-on refund; Admin decides per add-on after inspection; old add-ons never move to a replacement |
| D8 | Personalised items (engraving) | normal return rules / no change-of-mind return | ★ an add-on flagged **personalised** blocks "đổi ý" returns of that item; defects / wrong item still accepted |
| D9 | Invoice | add-on inside the item line / separate invoice line | ★ separate line (clear for the accountant), same VAT rate |
| D10 | Weight / shipping — **changed by the user 2026-10-23: add-ons may add to or replace the packaging, with product/variant overrides (business rule 36, implemented s15r)** | add-ons add weight / no | ★ no weight in this version (gift wrap is light); can add an optional weight later |
| D11 | Warehouse confirmation | must tick "done" per add-on before confirming packing / informational only | ★ informational in this version; a setting could make it mandatory later (like the scan rule) |
| D12 | Price limits | any price ≥ 0 | ★ price ≥ 0 (0 = free option such as a card message), max text length 200 — **user: price 0 allowed** |
| D13 | Stock (user 2026-10-23) | none / optional link to a stock item | **optional link** to a material variant + quantity per charge (gift wrap, ribbon) |

## Size
One additive migration (3 tables + cart line key), about 8 endpoints (Admin CRUD, customer list per product, cart/checkout
selection), tests through the harness (cart → checkout → order → packing list → refund → invoice).
