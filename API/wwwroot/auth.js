window.hrApi = async function (path, options = {}) {
  const response = await fetch(path, { ...options, credentials: 'same-origin', cache: 'no-store' });
  if (response.status === 401) {
    location.replace(
      '/login.html?return=' + encodeURIComponent(location.pathname + location.search),
    );
    throw Error('Войдите в аккаунт.');
  }
  if (!response.ok) {
    const body = await response.json().catch(() => ({}));
    throw Error(body.error || `Ошибка ${response.status}`);
  }
  return response.status === 204 ? null : response.json();
};
window.hrRefresh = async function () {
  const account = await hrApi('/api/account');
  window.hrAccount = account;
  const summary = document.querySelector('#account-summary');
  if (summary)
    summary.textContent = `${account.login} · ${account.isSubscribed ? 'Full' : 'Free'} · ${account.vacancyCount}/${account.vacancyLimit}`;
  return account;
};
window.hrReady = hrRefresh().catch((error) => {
  const target = document.querySelector('#account-summary');
  if (target) target.textContent = error.message;
  return null;
});
