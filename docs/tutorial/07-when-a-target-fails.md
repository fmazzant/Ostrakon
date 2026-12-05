# 7. When a target fails

[Tutorial](README.md) · Lesson code: [`Lesson07WhenATargetFails.cs`](../../samples/Ostrakon.Tutorial/Lessons/Lesson07WhenATargetFails.cs)

A file target rarely fails. A remote one fails every day: the collector restarts, the network drops, the database is in maintenance. Logging must survive all of it without slowing the application down, and without losing what it could not deliver. In Ostrakon this is not up to each target: **every target gets the same protection**, from the runner that wraps it.

## Retry with backoff

A target reports a failure by throwing. The runner then tries the same batch again, up to `RetryAttempts` times (3), waiting `RetryBaseDelay` (500 ms) before the first retry and doubling it at each one, with a little random jitter so that many instances do not retry in step. A short outage costs some delay, not a single entry.

Because the whole batch is retried, a target should write it **all or nothing**: one request per batch, one transaction per batch. Then a retry never writes an entry twice.

## The fallback file

When the retries are over, the batch is not dropped: it is written as JSON Lines to the **fallback file**, `{TargetName}-{yyyyMMdd}.jsonl` in `FallbackPath` (`logs/fallback`). The entries are there, in the format of [chapter 1](01-a-first-log.md), to be read or loaded later. The self-log says which target failed, how many entries, and why.

## The circuit breaker

A target that keeps failing should not be called at every batch: each call waits for a timeout, and a service that is already down does not need more traffic. After `CircuitBreakerThreshold` (5) batches failed in a row, the **circuit opens** for `CircuitBreakerDuration` (30 seconds): batches go straight to the fallback file, and the target is not called. When the time is up the circuit is **half-open**: the next batch gets **one** attempt. If it is written, the circuit closes and everything is as before; if not, it opens again.

## The others keep writing

Each target has its own runner, its own buffer of `TargetBufferCapacity` batches (100), its own retries and its own circuit. While one waits for a backoff, the others write. If a target is so slow that its buffer fills up, the next batches for it go to the fallback file, never back to the queue where they would hold up the others.

## The lesson

A `RemoteTarget` that throws while it is down, next to a `ListTarget` that never fails. Small numbers again: 2 retries, 20 ms then 40 ms apart, a circuit that opens after 2 failed batches, for 1 second.

```csharp
.Configure(x =>
{
    x.FallbackPath = folder.Fallback;
    x.RetryAttempts = 2;
    x.RetryBaseDelay = TimeSpan.FromMilliseconds(20);
    x.CircuitBreakerThreshold = 2;
    x.CircuitBreakerDuration = TimeSpan.FromSeconds(1);
})
.To(remote)
.To(local)
```

The lesson logs one order at a time and flushes after each, so every order is a batch of its own, and prints how many times the remote target was called for it.

1. The remote target fails twice, then answers.
2. It is down for orders 2, 3 and 4.
3. It is back; the lesson waits for the circuit's second, then logs order 5.

## Run it

```bash
dotnet run --project samples/Ostrakon.Tutorial -- 7
```

```text
The remote target fails twice, then answers:
  order 1: 3 attempts, written: True
The remote target is down:
  order 2: 3 attempts, written: False
  order 3: 3 attempts, written: False
  order 4: 0 attempts, written: False
The remote target is back, the circuit half-open:
  order 5: 1 attempt, written: True
The local target got: 1 2 3 4 5
fallback/: RemoteTarget-{today}.jsonl, ostrakon-selflog-{today}.txt
  RemoteTarget: Order 2 created
  RemoteTarget: Order 3 created
  RemoteTarget: Order 4 created
  self-log: Target 'RemoteTarget' could not write a batch of 1 entries; it was written to the fallback file.
  self-log: Target 'RemoteTarget' could not write a batch of 1 entries; it was written to the fallback file.
  self-log: Circuit of target 'RemoteTarget' opened for 1 s after 2 failed batches.
```

- **Order 1**: two failures, written at the third attempt. Nothing in the fallback file, nothing in the self-log: a retry that works is not an error.
- **Orders 2 and 3**: three attempts each, then the fallback file. After the second, the circuit opens.
- **Order 4**: **no attempt**. The circuit is open: the batch goes straight to the fallback file, in no time.
- **Order 5**: the circuit is half-open, one attempt decides, and it closes.
- **The local target** has all five orders: it never waited for the other one.
- **Nothing is lost**: what the remote target missed is in its fallback file, named after the type of the target. The self-log has one record per failed batch and one for the circuit; the lesson prints the first line of each, the records also hold the exception.

## Try it yourself

- Set `RetryAttempts = 0`. How many attempts does each order get?
- Do not wait before order 5. What happens to it, and where is it?
- Make the remote target fail only for orders above 3, with `CircuitBreakerThreshold = 5`. Does the circuit open?
- Read the whole self-log file, not only the first lines. Which exception is in it, and with which message?

## Remember

- A target reports a failure by throwing; it should write a batch all or nothing.
- A failed batch is retried with exponential backoff, then written to the fallback file, `{TargetName}-{yyyyMMdd}.jsonl` in `logs/fallback`.
- After 5 failed batches the circuit opens for 30 seconds: no calls, straight to the fallback file; then one attempt decides.
- Each target has its own buffer, retries and circuit: one target down never stops the others.

Next: [8. A target of your own](08-a-target-of-your-own.md)
