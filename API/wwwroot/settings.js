async function checkService() {
  const status = document.querySelector('#status');
  status.textContent = 'Проверка…';
  try {
    const response = await fetch('/api/health');
    const health = await response.json();
    status.textContent =
      health.dbReady && health.mlReady ? 'Сервис готов' : 'Анализ временно недоступен';
  } catch {
    status.textContent = 'Сервис недоступен';
  }
}
document.querySelector('#check').addEventListener('click', checkService);
checkService();
