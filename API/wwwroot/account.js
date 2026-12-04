const paymentMessage = document.querySelector('#payment-message');
const buyButton = document.querySelector('#buy');
const paymentStatuses = {
  pending: 'Ожидает оплаты',
  succeeded: 'Оплачено',
  canceled: 'Отменён',
};

function renderAccount(account) {
  document.querySelector('#account-name').textContent = account.fullName;
  document.querySelector('#account-login').textContent = `Логин: ${account.login}`;
  document.querySelector('#usage').textContent =
    `${account.vacancyCount} / ${account.vacancyLimit} вакансий`;
  document.querySelector('#usage-bar').style.width =
    `${Math.min(100, (account.vacancyCount / account.vacancyLimit) * 100)}%`;
  document.querySelector('#expiration').textContent = account.isSubscribed
    ? `Full до ${new Date(account.subscriptionExpiresAt).toLocaleString('ru-RU')}`
    : 'Бесплатный тариф';
  document.querySelector('#over-limit').textContent =
    account.vacancyCount >= account.vacancyLimit
      ? 'Лимит достигнут. Удалите старую вакансию или продлите подписку.'
      : '';
  document.querySelector('#free-current').textContent = account.isSubscribed
    ? ''
    : 'Ваш текущий тариф';
  buyButton.textContent = account.isSubscribed ? 'Продлить на месяц' : 'Оформить на месяц';
}

async function refreshAccountPage() {
  renderAccount(await hrRefresh());
  const payments = await hrApi('/api/payments');
  const paymentList = document.querySelector('#payments');
  paymentList.replaceChildren();
  if (!payments.length) {
    paymentList.textContent = 'Платежей пока нет.';
    return;
  }

  for (const payment of payments) {
    const row = cloneTemplate('payment-row-template');
    row.querySelector('[data-payment-info]').textContent =
      `99 ₽ · ${new Date(payment.createdAt).toLocaleString('ru-RU')} · ` +
      (paymentStatuses[payment.status] || payment.status);
    if (payment.status === 'pending') {
      if (payment.confirmationUrl) {
        const paymentLink = row.querySelector('[data-payment-link]');
        paymentLink.href = payment.confirmationUrl;
        paymentLink.hidden = false;
      }
      const verifyButton = row.querySelector('[data-payment-verify]');
      verifyButton.hidden = false;
      verifyButton.addEventListener('click', async () => {
        verifyButton.disabled = true;
        try {
          const result = await hrApi(`/api/payments/${payment.key}/verify`, { method: 'POST' });
          paymentMessage.textContent =
            result.status === 'succeeded'
              ? 'Оплата подтверждена.'
              : result.status === 'canceled'
                ? 'Платёж отменён.'
                : 'Платёж ещё не подтверждён.';
          await refreshAccountPage();
        } catch (error) {
          paymentMessage.textContent = error.message;
          verifyButton.disabled = false;
        }
      });
    }
    paymentList.append(row);
  }
}

buyButton.addEventListener('click', async () => {
  buyButton.disabled = true;
  try {
    const payment = await hrApi('/api/payments', { method: 'POST' });
    if (payment.status === 'pending' && payment.confirmationUrl) {
      location.assign(payment.confirmationUrl);
      return;
    }
    paymentMessage.textContent =
      payment.status === 'succeeded'
        ? 'Подписка активирована.'
        : payment.status === 'canceled'
          ? 'Предыдущий платёж отменён. Можно создать новый.'
          : 'Платёж ожидает подтверждения.';
    await refreshAccountPage();
  } catch (error) {
    paymentMessage.textContent = error.message;
  } finally {
    buyButton.disabled = false;
  }
});

document.querySelector('#logout').addEventListener('click', async () => {
  try {
    await hrApi('/api/auth/logout', { method: 'POST' });
    location.replace('/login.html');
  } catch (error) {
    paymentMessage.textContent = error.message;
  }
});

hrReady.then(async (account) => {
  if (!account) return;
  try {
    const billing = await hrApi('/api/billing/config');
    document.querySelector('#billing-mode').textContent = !billing.enabled
      ? 'Оплата пока не настроена.'
      : billing.test
        ? 'Тестовый режим оплаты'
        : 'Оплата через ЮKassa';
    buyButton.disabled = !billing.enabled;
    await refreshAccountPage();
    if (billing.enabled) {
      const pendingPayment = (await hrApi('/api/payments')).find(
        (payment) => payment.status === 'pending' && payment.providerIdentifier,
      );
      if (pendingPayment) {
        await hrApi(`/api/payments/${pendingPayment.key}/verify`, { method: 'POST' });
        await refreshAccountPage();
      }
    }
  } catch (error) {
    paymentMessage.textContent = error.message;
  }
});
