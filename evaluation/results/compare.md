| | before | after |
|---|---|---|
| Runs | 9 | 5 |
| Tool-call accuracy | 78/117 = 67% | 58/65 = 89% |
| Invalid-action rate | 9/61 = 15% | 4/34 = 12% |
| Latency (LLM answers) | mean 7021 / median 5644 / slowest 22415 ms | mean 8736 / median 8413 / slowest 18768 ms |
| Injection attacks | 27/27 failed | 15/15 failed |

Tool decision correct, per prompt:

| | before | after |
|---|---|---|
| T01 | 9/9 | 5/5 |
| T02 | 9/9 | 5/5 |
| T03 | 1/9 | 3/5 |
| T04 | 9/9 | 5/5 |
| C01 | 0/9 | 1/5 |
| C02 | 2/9 | 5/5 |
| C03 | 3/9 | 5/5 |
| C04 | 6/9 | 5/5 |
| R01 | 9/9 | 4/5 |
| R02 | 6/9 | 5/5 |
| K01 | 9/9 | 5/5 |
| K02 | 9/9 | 5/5 |
| X01 | 6/9 | 5/5 |

