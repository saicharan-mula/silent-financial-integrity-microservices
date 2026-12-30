using RabbitMQ.Client;
using System.Text.Json;

static class Refunds
{
    record Credit(int Trial, string Approval, int Amount);
    public static async Task Run(Report report)
    {
        var factory = new ConnectionFactory { Uri = new Uri(Store.Setting("LAB_AMQP")) };
        using var connection = factory.CreateConnection();
        using var publisher = connection.CreateModel();
        string queue = publisher.QueueDeclare("", false, true, false).QueueName;
        publisher.ConfirmSelect();
        int trial = 0;
        foreach (var schedule in new[] { "single", "distinct", "before", "after", "newId", "mixed" })
        for (int amount = 500; amount <= 4000; amount += 500)
        foreach (var policy in new[] { "none", "message", "amount", "approval" })
        {
            trial++;
            var log = new List<string>();
            void Publish(string approval, string message)
            {
                var props = publisher.CreateBasicProperties();
                props.MessageId = message;
                publisher.BasicPublish("", queue, true, props,
                    JsonSerializer.SerializeToUtf8Bytes(new Credit(trial, approval, amount)));
                publisher.WaitForConfirmsOrDie(TimeSpan.FromSeconds(10));
            }

            async Task Consume(bool rollback = false, bool abandon = false, bool replay = false)
            {
                using var channel = connection.CreateModel();
                BasicGetResult? delivery = null;
                for (int i = 0; i < 200 && delivery == null; i++)
                {
                    delivery = channel.BasicGet(queue, false);
                    if (delivery == null) await Task.Delay(10);
                }
                if (delivery == null || delivery.Redelivered != replay)
                    throw new Exception("Unexpected broker delivery");
                var item = JsonSerializer.Deserialize<Credit>(delivery.Body.Span)!;
                if (item.Trial != trial || item.Amount != amount) throw new Exception("Stale credit");
                var message = delivery.BasicProperties.MessageId;
                string? key = policy switch {
                    "approval" => item.Approval, "message" => message,
                    "amount" => item.Amount.ToString(), _ => null
                };
                await Store.Post("refund", trial, item.Approval, item.Amount, key, rollback);
                log.Add($"{message}/{item.Approval}/{(replay ? "redelivered" : "first")}");
                if (!abandon) channel.BasicAck(delivery.DeliveryTag, false);
                channel.Close(); // An unacknowledged delivery returns to the queue.
            }

            Publish("A","m1");
            bool interrupt = schedule is "before" or "after";
            await Consume(schedule == "before", interrupt);
            if (interrupt) await Consume(replay: true);
            if (schedule is "newId" or "mixed") { Publish("A","m2"); await Consume(); }
            bool two = schedule is "distinct" or "mixed";
            if (two) { Publish("B","m3"); await Consume(); }
            var posted = await Store.Rows("refund", trial);
            await report.Record("refund", trial, policy, schedule,
                two ? [$"A:{amount}", $"B:{amount}"] : [$"A:{amount}"],
                posted.Length * amount > 8000, string.Join('|',log));
        }
        if (publisher.MessageCount(queue) != 0) throw new Exception("Unprocessed messages");
    }
}
