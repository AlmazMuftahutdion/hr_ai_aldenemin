const statusLabels = { open: 'Открыта', paused: 'На паузе', closed: 'Закрыта' };
let vacancies = [];
let selectedVacancyId = new URLSearchParams(location.search).get('id');
let analysisPending = false;

function showMessage(message = '') {
  document.querySelector('#message').textContent = message;
}

function selectVacancy(identifier) {
  selectedVacancyId = identifier;
  history.replaceState(
    null,
    '',
    identifier ? `?id=${encodeURIComponent(identifier)}` : location.pathname,
  );
  renderVacancies();
}

function renderVacancies() {
  const list = document.querySelector('#list');
  const query = document.querySelector('#search').value.toLowerCase();
  const statusFilter = document.querySelector('#status-filter').value;
  const visibleVacancies = vacancies.filter(
    (vacancy) =>
      `${vacancy.title} ${vacancy.company || ''}`.toLowerCase().includes(query) &&
      (statusFilter === 'all' || statusFilter === (vacancy.status || 'open')),
  );

  list.replaceChildren();
  document.querySelector('#count').textContent =
    `${vacancies.length}/${window.hrAccount?.vacancyLimit || 5}`;
  if (!visibleVacancies.length) {
    const empty = cloneTemplate('vacancy-empty-template');
    empty.textContent = query ? 'Ничего не найдено' : 'Пока нет вакансий';
    list.append(empty);
  }
  for (const vacancy of visibleVacancies) {
    const item = cloneTemplate('vacancy-item-template');
    item.classList.toggle('selected', vacancy.id === selectedVacancyId);
    item.querySelector('[data-title]').textContent = vacancy.title;
    item.querySelector('[data-caption]').textContent =
      `${vacancy.company || 'Компания не указана'} · ${statusLabels[vacancy.status || 'open']}`;
    item.addEventListener('click', () => selectVacancy(vacancy.id));
    list.append(item);
  }

  const selectedVacancy = vacancies.find((vacancy) => vacancy.id === selectedVacancyId);
  if (selectedVacancy) renderVacancyReport(selectedVacancy);
  else document.querySelector('#report').replaceChildren(cloneTemplate('report-empty-template'));
}

async function loadVacancies() {
  try {
    await hrRefresh();
    vacancies = await hrApi('/api/vacancies');
    if (!vacancies.some((vacancy) => vacancy.id === selectedVacancyId)) {
      selectedVacancyId = vacancies[0]?.id || null;
    }
    renderVacancies();
  } catch (error) {
    showMessage(`Не удалось загрузить вакансии: ${error.message}`);
  }
}

async function analyzeVacancy(identifier, model) {
  if (analysisPending) return;
  analysisPending = true;
  renderVacancies();
  showMessage('Анализ выполняется…');
  try {
    const report = await hrApi(`/api/vacancies/${identifier}/analyze`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify({ model }),
    });
    vacancies = vacancies.map((vacancy) => (vacancy.id === identifier ? report : vacancy));
    showMessage('Отчёт готов.');
  } catch (error) {
    showMessage(error.message);
  } finally {
    analysisPending = false;
    renderVacancies();
    history.replaceState(
      null,
      '',
      selectedVacancyId ? `?id=${encodeURIComponent(selectedVacancyId)}` : location.pathname,
    );
  }
}

async function analyzeImportedVacancy(identifier) {
  const vacancy = vacancies.find((item) => item.id === identifier);
  if (!vacancy || !['local-demo', 'source-extract'].includes(vacancy.analysisMode)) return;
  await analyzeVacancy(identifier, window.hrAccount?.isSubscribed ? 'full' : 'lite');
}

document.querySelector('#status-filter').addEventListener('change', renderVacancies);
document.querySelector('#search').addEventListener('input', renderVacancies);
document
  .querySelector('#home')
  .addEventListener('click', () => selectVacancy(vacancies[0]?.id || null));

const vacancyDialog = document.querySelector('#vacancy-dialog');
document.querySelector('#manual').addEventListener('click', () => vacancyDialog.showModal());
document.querySelector('#cancel-manual').addEventListener('click', () => vacancyDialog.close());
document.querySelector('#vacancy-form').addEventListener('submit', async (event) => {
  event.preventDefault();
  const form = event.currentTarget;
  const submitButton = form.querySelector('button[type="submit"]');
  submitButton.disabled = true;
  const input = Object.fromEntries(new FormData(form));
  input.skills = input.skills
    .split(',')
    .map((skill) => skill.trim())
    .filter(Boolean);
  try {
    const vacancy = await hrApi('/api/vacancies', {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(input),
    });
    vacancyDialog.close();
    form.reset();
    selectedVacancyId = vacancy.id;
    await loadVacancies();
    selectVacancy(vacancy.id);
    await analyzeImportedVacancy(vacancy.id);
  } catch (error) {
    showMessage(error.message);
  } finally {
    submitButton.disabled = false;
  }
});

async function checkHealth() {
  const status = document.querySelector('#service-status');
  try {
    const health = await hrApi('/api/health');
    status.dataset.ready = String(health.dbReady && health.mlReady);
    status.textContent =
      health.dbReady && health.mlReady ? 'Сервис готов' : 'Анализ временно недоступен';
  } catch {
    status.dataset.ready = 'false';
    status.textContent = 'Сервис недоступен';
  }
}

hrReady.then(async (account) => {
  if (!account) return;
  await loadVacancies();
  const params = new URLSearchParams(location.search);
  if (params.has('scan') && params.get('id') === selectedVacancyId) {
    await analyzeImportedVacancy(selectedVacancyId);
  }
});

checkHealth();
setInterval(checkHealth, 15000);
