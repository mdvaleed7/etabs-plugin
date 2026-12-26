# Engineering Benchmark Approval Sheet (Trust Rule #3)

> **Status: `DRAFT` — Awaiting Human Engineer Sign-Off**  
> Per Trust Rule #3, **unapproved expected values NEVER count as `PASS`**. Until the repository owner independently verifies each row below and updates `"approval_status": "APPROVED"` (with `approved_by` and `approved_date_utc`) in [`foundation_benchmarks.json`](foundation_benchmarks.json), Gate **G4** reports **`BLOCKED`**.

| ID | Standard & Edition | Clause | Metric & Units | Independent Hand Calculation | Expected Value | Tolerance | Approval Status |
|---|---|---|---|---|---:|---:|---|
| `BM-FND-01` | IS 1904:1986 | Rigid base equilibrium | `rigid_q_max_kpa` (`kPa`) | $A=6.25\text{ m}^2$, $W_{\text{ob}}=201.5625\text{ kN}$, $q=(950+201.5625)/6.25$ | `184.25` | `±0.01` | `DRAFT` |
| `BM-FND-02` | IS 1904:1986 | Biaxial + shear transfer `q_max` | `rigid_q_max_kpa` (`kPa`) | $q_0=176.25$, $M_{x,b}=105$, $M_{y,b}=140$, $Z=2.60417$, $176.25+245/2.60417$ | `270.33` | `±0.01` | `DRAFT` |
| `BM-FND-03` | IS 1904:1986 | Biaxial + shear transfer `q_min` | `rigid_q_min_kpa` (`kPa`) | $q_{\min}=176.25-94.08$ | `82.17` | `±0.01` | `DRAFT` |
| `BM-FND-04` | IS 456:2000 | Table 19 (`M25`, `pt=0.25%`) | `is456_tau_c_mpa` (`MPa`) | Official BIS IS 456:2000 Table 19 direct value | `0.360` | `±0.001` | `DRAFT` |
| `BM-FND-05` | IS 456:2000 | Cl. 31.6.3.1 punching (`0.3×0.9` col) | `is456_punching_util` (`—`) | $d_{\text{avg}}=484$, $b_0=4.336$, $k_s=5/6$, $V_p=1231.214$, $V_{cp}=2186.069$ | `0.563209` | `±0.001` | `DRAFT` |
| `BM-FND-06` | ACI 318-19 | Table 22.6.5.2 punching (`λs`) | `aci318_punching_util` (`—`) | $d_{\text{avg}}=484$, $\lambda_s=0.825347$, $V_u=1097.039$, $\phi V_c=1954.568$ | `0.561269` | `±0.001` | `DRAFT` |
| `BM-FND-07` | IS 456:2000 | Cl. 34.2.3 & Annex G flexure | `is456_flexure_ast_x_mm2` (`mm²`) | $M_u=504.30\text{ kN}\cdot\text{m}$, $b=2500$, $d_x=492$, quadratic Annex G | `2455.54` | `±1.0` | `DRAFT` |

### How to Approve
1. Independently verify each calculation and tolerance above.
2. Edit `AutoVerify/benchmarks/foundation_benchmarks.json`: set `"approval_status": "APPROVED"`, `"approved_by": "<your name/GitHub handle>"`, `"approved_date_utc": "<ISO-8601>"`.
3. Re-generate `AutoVerify/protected_manifest.json` SHA-256 hashes (human-only protected update) and commit to the protected base branch.
