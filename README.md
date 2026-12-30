# An Empirical Study of Silent Financial Integrity Violations in AI-Generated Microservices Under Distributed System Failures

**Sai Charan Mula**  
C# 12 · .NET 8 · ASP.NET Core · SQL Server 2022 · RabbitMQ 4

This repository accompanies the two-model manuscript. It tests how duplicate payments, missing refunds and misallocated postings can escape application checks. The lab uses synthetic transactions only. The reported counts describe selected fault schedules and cannot estimate production failure rates.

| Experiment | Archived observations per run |
| --- | --- |
| [Checkout, refunds and concurrent writes](evidence/run1/summary.csv) | 156 incorrect ledgers in 447 cases, plus four separate controls |
| [Split payments](evidence/allocation1/enumeration.csv) | Two of 65,280 ordered plan pairs agree on every three-field summary despite differing on all eight postings |
| [Generated refund methods](extension/Policies.cs) | 28 incorrect ledgers in 108 generated-policy cases, plus 18 separate control cases |

## Interpreting the checks

A passing check means the verifier reproduced the archived observations. For example, the batch check expects 88 incorrect outputs among 216 sequences. The saved compiler diagnostic belongs to a historical model response. See [source attribution and repeated model samples](PROVENANCE.md) for details.

## Quick start

Install the .NET 8 SDK and run the following from the repository root. This path reads the archived evidence without SQL Server, RabbitMQ, Docker or model downloads.

```bash
bash verify-study.sh
```

The baseline verifier regenerates two SVG charts. [Replay](Replay/Program.cs) independently checks the allocation projections and the two refund extensions with and without a .NET activity listener. The batch checks reproduce raw Qwen and type-repaired SmolLM2 outcomes. A successful verification means that the saved results agree with the checks, including the deliberately incorrect cases.

For Windows without Bash, run these commands individually.

```powershell
dotnet run --project verify -c Release -- evidence/run1 evidence/run2
dotnet run --project Replay -c Release -- evidence
dotnet run --project batch -c Release -- verify evidence/batch.jsonl
dotnet run --project batch -c Release -- verify evidence/s-repaired.jsonl repaired
```

## Reproduction notes

- [Live service setup](#rerun-the-experiments) uses disposable local services. Keep these running for the optional extensions. Use fresh output directories for each experiment.
- The original synthetic data used integer units labelled INR. The manuscript and this guide display those same integers as illustrative US dollars. No exchange rate or currency conversion was applied.
- The archive preserves execution timestamps and raw outputs. Each repeat is a separate run of the same design. The separate five-model study is outside this repository.
- An OpenAI coding assistant contributed to the baseline code, experiment design, verification tooling and documentation. Qwen2.5-Coder and SmolLM2 generated individual methods under shared contracts. These experiments do not compare complete independently generated services.

## Generated refund policies

[Generation inputs](generation/) · [C# service and monitor](extension/) · [Run 1](evidence/ext1/results.jsonl) · [Run 2](evidence/ext2/results.jsonl) · [Batch implementations](batch/)

Two local models completed the same C# task in independent processes. The constrained task selected a key, acceptance predicate and SQL strategy. The unconstrained task generated a whole batch method. The infrastructure is shared. These are small component tests, not independent full applications, production observations or a model leaderboard. No actual payment provider or customer records were used.

### Full solution verification after package restore

Use .NET 8 in the repository root. No model download is needed to verify the recorded results. NuGet access is needed for a fresh restore.

```bash
dotnet build FinancialIntegrity.sln -c Release -m:1
for d in evidence/ext1 evidence/ext2; do
  dotnet extension/bin/Release/net8.0/Extension.dll verify "$d"
done
dotnet batch/bin/Release/net8.0/Batch.dll verify evidence/batch.jsonl
dotnet batch/bin/Release/net8.0/Batch.dll verify evidence/s-repaired.jsonl repaired
```

### Fresh database and broker experiments

Follow the isolated SQL Server and RabbitMQ setup in “Rerun the experiments” below. With both services running, LAB_SQL and LAB_AMQP set, and the solution built, execute the following. Use fresh output paths. The service runs on a local ephemeral port. Each run uses new SQL table names and exclusive queues. Do not supply production connections. A hard interruption of the driver can leave disposable test tables behind.

```bash
for i in 1 2; do
  export EXT_ID=$(cat /proc/sys/kernel/random/uuid)
  dotnet extension/bin/Release/net8.0/Extension.dll run "runs/ext$i"
done
```

A trial has one approved $500 entry, except different and tenant, which have two. The nine schedules are a single posting, identical retry, fresh message ID, distinct approval, another merchant with the same approval, changed amount ($400 after $500), eight concurrent HTTP requests with fresh IDs, exit 47 after SQL commit before HTTP reply, and withheld event dispatch. The driver closes the unacknowledged channel after observing exit, restarts Kestrel and checks RabbitMQ redelivery. All but the parallel case pass input through the broker. Parallel requests have no start barrier. Each SQL insert writes its outbox entry atomically using OUTPUT INTO. The two controls use merchant and approval plus strict amount equality under different SQL strategies. The approved amount is set by the harness. Real deployments must obtain approval data from a trusted source.

For each run the 12 generated decisions produced 28 incorrect ledgers in 108 cases, including 13/54 for q and 15/54 for s. The two controls had 0/18. The duplicate flag covered 27, with one missing payment separately flagged. Expected rows were fixed before requests. The online monitor compares multiplicities and the offline checker sorts records. They share expected data. The event flag compares ledger, outbox and SQL receipts before repair. Only the empty-receipt gap is automatically replayed. The other technical flag reports restart/redelivery. Each flagged case sends one alert through a separate queue. Trace records contain UTC times, trial IDs, actions and dispositions. This is a synthetic end-of-case audit without a continuously running watchdog, real on-call routing or durable alert transport.

### Generation provenance

- q uses [Qwen2.5-Coder-0.5B-Instruct](https://huggingface.co/Qwen/Qwen2.5-Coder-0.5B-Instruct-GGUF/resolve/main/qwen2.5-coder-0.5b-instruct-q4_k_m.gguf).
- s uses [SmolLM2-1.7B-Instruct](https://huggingface.co/bartowski/SmolLM2-1.7B-Instruct-GGUF/resolve/main/SmolLM2-1.7B-Instruct-Q4_K_M.gguf).
- Both are Q4_K_M GGUF files. Compare SHA-256 with generation/raw/{q,s}.sha256. Inference used llama.cpp b5046 (74d4f5b0), CPU, four threads. Set QWEN and SMOL to absolute paths and put llama-cli and its libraries on the path. From generation/ run bash generate.sh new-raw and bash open.sh new-free. Runtime, CPU and sampling can change fresh outputs. Preserve archived evidence. Review new code before compiling. No weights are redistributed.
- generation/raw contains every constrained completion. Only the CLI end marker and trailing whitespace were removed before wrapping the methods in named classes. Seeds identify samples. Two identical pairs were retained. Eleven outputs selected the insert path. Controls are engineering checks, not independent human submissions.
- generation/free contains greedy unconstrained completions. From repository root, bash generation/wrap.sh s reconstructs the original second method. Compile in a disposable copy of batch with that output replacing Generated.cs. See evidence/s-compile.txt for the compiler diagnostics. Changing only the tuple type of Approval from int to string and renaming the wrapper for side-by-side use produces Repaired.cs. Never count this repair as an initial success.
- Batch digits 0–5 denote M/A/m1/500, M/A/m2/500, N/A/m3/500, M/B/m4/500, M/A/m5/400 and M/A/m6/600. Every approved amount is 500. The test covers all 216 length-three sequences with replacement. Both the raw q method and repaired s method failed the same 88. These tests do not touch SQL or RabbitMQ. Each JSON line identifies input order and returned message IDs.


## Split-payment extension

One message can generate exactly eight postings totalling $6,000 with the right recipient totals while assigning the wrong amount to all eight individual legs. See plans 105 and 150 in [the replay log](evidence/allocation1/redelivery.csv).

To recompute all 65,280 unequal ordered comparisons and verify the two archived redelivery runs without live services, install the .NET 8 SDK and run from the repository root. Restore requires NuGet access on first use.

```bash
dotnet run --project allocation -c Release -- check evidence/allocation1
dotnet run --project allocation -c Release -- check evidence/allocation2
```

For a fresh execution, follow the service setup below first. While LAB_SQL and LAB_AMQP are set and the two services are running, use new output directories.

```bash
dotnet run --project allocation -c Release -- run runs/split1
dotnet run --project allocation -c Release -- run runs/split2
```

The C# program [allocation/Program.cs](allocation/Program.cs) uses the bit at position 4×approval + 2×invoice + recipient to represent $500 (0) or $1,000 (1). The least significant bit is the first leg. Each batch has two possible approvals, two invoices and two recipients. In the CSV, unchanged reads version 1 before the head changes, latest reads the new version, and pinned reads the version in the original message. All three share one redelivery. The redelivered flag is required and checked before the program records a row. The last three fields count the postings in each branch.

The original study counts 447 cases plus four controls. Separately, the extension runs 256 RabbitMQ redeliveries per execution. The [enumeration](evidence/allocation1/enumeration.csv) compares 256 × 255 ordered pairs in memory. Do not add these figures together. The 240 changed plans are a constructed test population. There is no estimate of real-world failure probability or AI model ranking. The allocation experiment uses a SQL session-local temporary table and an exclusive queue.

## Baseline study

This repository reproduces a controlled fault-injection study. All financial entries are synthetic integer amounts displayed as USD. There is no live payment provider. Two Kestrel processes expose local checkout and gateway endpoints. A C# runner publishes and consumes RabbitMQ refund messages and also exercises competing SQL Server writes.

## Verify the archived evidence

From the repository root with the .NET 8 SDK, run

```bash
dotnet run --project verify -c Release -- evidence/run1 evidence/run2
```

The verifier uses only .NET. It compares sorted postings with the authorised instructions, verifies case counts, audit classifications, HTTP results and broker redelivery markers, and writes the two measured charts to figures/. It requires no server processes.

| Workload | Cases | Incorrect | Simple check detected | SQL audit detected |
|---|---:|---:|---:|---:|
| Payments | 120 | 40 | 8 | 40 |
| Refunds | 192 | 56 | 6 | 56 |
| Concurrent writes | 135 | 60 | 60 | 60 |
| Total | 447 | 156 | 74 | 156 |

![Detection by workload](figures/fig6.svg)

Four additional balanced controls are kept separate. The repeated run checks reproducibility. Each baseline run has 451 records. See [first run](evidence/run1/summary.csv) and [second run](evidence/run2/summary.csv).

## Rerun the experiments

Use an isolated x86-64 Linux development machine with .NET 8 SDK, Docker Compose v2 and ports 1433 and 5672 free. Allow several minutes for images, restore and process restarts. This setup binds the database and broker to loopback. Review [SQL Server Developer licensing](https://go.microsoft.com/fwlink/?LinkId=746388) before starting. Only set ACCEPT_EULA to Y if you accept. Use an isolated test instance with disposable credentials. The sample uses the administrator login only for the temporary local lab.

```bash
export ACCEPT_EULA=Y
export SQL_PASSWORD="Lab7_$(openssl rand -hex 16)"
export MQ_PASSWORD="$(openssl rand -hex 18)"
docker compose up -d --wait
export LAB_SQL="Server=127.0.0.1;Database=tempdb;User Id=sa;Password=$SQL_PASSWORD;Encrypt=true;TrustServerCertificate=true;Connect Timeout=15"
export LAB_AMQP="amqp://research:$MQ_PASSWORD@127.0.0.1:5672"
dotnet build FinancialIntegrity.sln -c Release -m:1
dotnet run --project src -c Release --no-build
dotnet run --project src -c Release --no-build
```

Each execution prints a new directory inside runs/. On a fresh checkout with exactly two completed runs, verify both and shut down the disposable services with

```bash
dotnet run --project verify -c Release -- runs/*/
docker compose down -v
unset SQL_PASSWORD MQ_PASSWORD LAB_SQL LAB_AMQP ACCEPT_EULA
```

If using existing local services, supply LAB_SQL and LAB_AMQP directly and skip the Compose commands. The SQL login needs permission to create and drop the experiment's own table with a filtered unique index. The database must support OPENJSON. The AMQP account needs queue declaration, publish and consume permissions. The main process starts its own worker processes with the dotnet executable on PATH. Avoid committing credentials.

## Reading the code

- [Payments.cs](src/Payments.cs) starts a checkout and gateway on ephemeral loopback ports. Each payment is retried at most once. A first status of 0 records a lost HTTP response. The exit schedule terminates the checkout child with code 47 and restarts it.
- [Refunds.cs](src/Refunds.cs) uses publisher confirmations and manual acknowledgements. Closing an unacknowledged channel after rollback or commit triggers actual redelivery on a new channel. A new-ID replay uses a separate publish after acknowledgement.
- [Store.cs](src/Store.cs) scopes each trial by stage and ID inside one random temporary lab table. Separate calls commit independently. Filtered uniqueness applies to non-null tokens. The SQL audit sums expected and observed occurrences by operation and amount.
- [Program.cs](src/Program.cs) releases competing tasks, exercises four extra controls, and exports JSON Lines and CSV. In the trace, payment order rows are separate from gateway captures. Refund traces list message ID, approval and delivery type. Race traces list the submitted IDs.
- [Verify](verify/Program.cs) checks the saved results. SQL and C# apply the same definition of correctness. This check cannot establish real-world accuracy.

## Scope

Two runs on Linux used .NET 8.0.15, SQL Server Developer 16.0.4205.1 and RabbitMQ 4.0.5 installed directly. Compose is an optional launcher and its tags may resolve to other patch versions. A single host and shared SQL instance limit isolation. Queue storage is transient. The consumer opens a fresh channel for each delivery. We did not crash a broker or database server. Concurrent tasks can finish in different orders, so the surviving operation ID can vary. The timed SQL query excludes checkout latency.

An OpenAI coding assistant generated the implementation, evidence checks and documentation under explicit experimental instructions. The deliberately varied safeguards do not estimate the prevalence of defects in generated programs. The extension tests five verification functions on synthetic refunds and compares two models at method level. Full independently generated services and real deployments remain outside this study.

## SQL Server query benchmark

Before shutting down SQL Server, run the following once per fresh run directory. Keep LAB_SQL set. Each command writes timing.csv alongside the new trial records. The benchmark refuses to overwrite an existing timing file.

```bash
for folder in runs/*/; do
  dotnet run --project src -c Release --no-build -- benchmark "$folder"
done
```

Benchmark.cs loads 447 cases and four controls into a SQL Server temporary table. It discards five warm-up iterations and records 100 client-side durations including the SQL round trip and reading the flagged IDs. Every iteration checks the full set against the stored labels. The original median and nearest-rank p95 were 2.00 and 3.66 ms for run 1 and 1.72 and 4.18 ms for run 2. Timing varies with hardware and load. This microbenchmark does not measure application latency.

The archived trial data were produced by two complete executions. Benchmark mode was added afterwards and executed against both stored datasets. The solution includes no real financial information or credentials.
