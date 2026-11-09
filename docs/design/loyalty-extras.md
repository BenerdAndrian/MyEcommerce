# Loyalty extras (s15q) — APPROVED 2026-10-22 (all ★), C + B implemented 2026-10-23

User addition (2026-10-22): every redemption setting must be admin-editable — enable on/off, point value (100 VND), max % of product amount (50 %), minimum points per use (10), point lifetime (12 months), order of application (default after promotions and vouchers). Implemented: C (rank notifications + reminder), B (admin adjustment + spendable-point lots), **A (redeem at checkout, 2026-10-23)** with the order of application fixed after promotions + vouchers (user 2026-10-23) and refund-after-spend deducting to 0. Partial cancellation (carrier-cancelled parcels only) does not return points proportionally.

Current state (policy 29, `Modules/Users/Loyalty/`): points are earned once per Completed order from the paid product
amount (`floor(net / Loyalty.MoneyPerPoint)`, default 10 000 VND = 1 point) and deducted when a product refund completes.
The ledger `LoyaltyPointEntries` has two kinds (`Earn`, `RefundDeduct`); points only **qualify a membership rank**
(points earned inside the rank's window). Nothing spends points, Admin cannot adjust them, and no one is notified when a
rank changes. The three extras below each need business decisions. Recommendations are marked ★.

## A. Redeeming points at checkout
| # | Decision | Options | ★ Recommendation |
|---|---|---|---|
| A1 | Does spending points lower the rank? | (a) one balance: spending lowers rank points; (b) two views of the same ledger: rank points = earned − refund deductions (spending ignored), spendable balance = earned − deductions − redeemed − expired | ★ (b): customers are not punished in rank for using points |
| A2 | Value of 1 point | admin setting `Loyalty.PointValue` (VND per point) | ★ setting, default 100 VND (= 1 % back at the default earn rate); value snapshotted on the order |
| A3 | What points can pay for | products only / products + shipping | ★ products only (after promotions), never shipping |
| A4 | Limits per order | max % of the product amount after promotions; minimum points per use | ★ max 50 % (setting `Loyalty.MaxRedeemPercent`), minimum 10 points (setting) |
| A5 | Together with vouchers / coupons | allowed / not allowed | ★ allowed, applied **after** all promotions |
| A6 | Order cancelled / unpaid order expires | return points / keep spent | ★ return all points (reserved at placement like vouchers, consumed when paid / confirmed, released on cancel/expiry) |
| A7 | Refund after delivery (after-sale return) | return points proportionally / refund money only | ★ points are a discount spread over the items like a voucher (paid price already lower), so the refund follows the paid price and **no** points come back; the earned points of the returned part are deducted as today |
| A8 | Do spendable points expire? | never / N months after earning | ★ 12 months after earning (setting `Loyalty.PointLifetimeMonths`, 0 = never); first earned, first spent |
| A9 | Earning on an order paid partly with points | earn on the money paid only | ★ yes: earn from the paid amount (already excludes the points discount) — consistent with policy 29 |

## B. Manual point adjustment by Admin
| # | Decision | Options | ★ Recommendation |
|---|---|---|---|
| B1 | Allowed? who? | Admin only | ★ Admin only, `POST api/admin/users/{id}/loyalty/adjustments { points (+/−), reasonTemplateId?, reason? }` |
| B2 | Reason | required / optional | ★ required — reuse the reason templates (new purpose "Điều chỉnh điểm") |
| B3 | Counts for rank? | rank + balance / balance only | ★ both (it corrects the ledger, e.g. a missed order), with a flag to make it balance-only for gifts/compensation |
| B4 | Negative result | allowed / not below 0 | ★ never below 0 spendable points |
| B5 | Customer sees it | yes, as a ledger line with the reason text | ★ yes + in-app notification |

## C. Notifications about rank
| # | Decision | Options | ★ Recommendation |
|---|---|---|---|
| C1 | When | upgrade / renew / downgrade / dropped / expiring soon | ★ upgrade, downgrade, dropped, and a reminder N days before `ValidUntil` when the customer would drop (setting, default 7 days) |
| C2 | Channel | in-app + realtime (exists) / email | ★ in-app + realtime now; email later (needs the shop's email domain) |
| C3 | Points expiring (if A8) | reminder before points expire | ★ one reminder 7 days before |

## Order of work after approval
C (no schema change, small) → B (ledger kind + endpoint + reason purpose; additive migration) → A (largest: checkout + placement + reservation + refund interplay; additive migration).
