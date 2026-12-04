sealed partial class MySqlStorage
{
    public List<PaymentRecord> Payments()
    {
        using var connection = Open();
        using var command = Command(
            connection,
            null,
            "SELECT payment_key,provider_payment_identifier,status,confirmation_url,created_at FROM payments WHERE user_identifier=@owner ORDER BY created_at DESC LIMIT 50",
            ("@owner", _ownerIdentifier)
        );
        using var reader = command.ExecuteReader();
        var items = new List<PaymentRecord>();
        while (reader.Read())
            items.Add(
                new(
                    Guid.Parse(reader.GetString(0)),
                    Text(reader, 1),
                    reader.GetString(2),
                    Text(reader, 3),
                    Date(reader, 4)
                )
            );
        return items;
    }

    public PaymentRecord PendingPayment()
    {
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        LockPlan(connection, transaction);
        using var command = Command(
            connection,
            transaction,
            "SELECT payment_key,provider_payment_identifier,status,confirmation_url,created_at FROM payments WHERE user_identifier=@owner AND status='pending' ORDER BY created_at DESC LIMIT 1",
            ("@owner", _ownerIdentifier)
        );
        PaymentRecord? result = null;
        using (var reader = command.ExecuteReader())
            if (reader.Read())
                result = new(
                    Guid.Parse(reader.GetString(0)),
                    Text(reader, 1),
                    reader.GetString(2),
                    Text(reader, 3),
                    Date(reader, 4)
                );
        if (result is null)
        {
            result = new(Guid.NewGuid(), null, "pending", null, DateTimeOffset.UtcNow);
            Exec(
                connection,
                transaction,
                "INSERT INTO payments(payment_key,user_identifier,created_at) VALUES(@key,@owner,UTC_TIMESTAMP())",
                ("@key", result.Key.ToString()),
                ("@owner", _ownerIdentifier)
            );
        }
        transaction.Commit();
        return result;
    }

    public void AttachPayment(Guid key, string provider, string? url)
    {
        using var connection = Open();
        Exec(
            connection,
            null,
            "UPDATE payments SET provider_payment_identifier=@provider,confirmation_url=@url WHERE payment_key=@key AND user_identifier=@owner AND status='pending' AND (provider_payment_identifier IS NULL OR provider_payment_identifier=@provider)",
            ("@provider", provider),
            ("@url", url),
            ("@key", key.ToString()),
            ("@owner", _ownerIdentifier)
        );
    }

    public void CompletePayment(Guid key, string provider, string status)
    {
        if (status is not ("succeeded" or "canceled"))
            return;
        using var connection = Open();
        using var transaction = connection.BeginTransaction();
        LockPlan(connection, transaction);
        var changed = Exec(
            connection,
            transaction,
            "UPDATE payments SET status=@status,paid_at=IF(@status='succeeded',UTC_TIMESTAMP(),NULL) WHERE payment_key=@key AND provider_payment_identifier=@provider AND user_identifier=@owner AND status='pending'",
            ("@status", status),
            ("@key", key.ToString()),
            ("@provider", provider),
            ("@owner", _ownerIdentifier)
        );
        if (changed == 1 && status == "succeeded")
            Exec(
                connection,
                transaction,
                "UPDATE users SET subscription_expires_at=DATE_ADD(GREATEST(COALESCE(subscription_expires_at,UTC_TIMESTAMP()),UTC_TIMESTAMP()),INTERVAL 1 MONTH) WHERE identifier=@owner",
                ("@owner", _ownerIdentifier)
            );
        transaction.Commit();
    }
}
