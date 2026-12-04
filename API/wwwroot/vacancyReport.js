function appendListItems(target, items) {
  for (const item of items) {
    const listItem = cloneTemplate('report-list-item-template');
    listItem.textContent = item;
    target.append(listItem);
  }
}

function renderReportSection(target, heading, items) {
  if (!items?.length) return;
  const section = cloneTemplate('report-section-template');
  section.querySelector('[data-section-title]').textContent = heading;
  appendListItems(section.querySelector('[data-section-items]'), items.slice(0, 6));
  if (items.length > 6) {
    section.querySelector('[data-section-more]').hidden = false;
    section.querySelector('[data-more-count]').textContent = `Ещё ${items.length - 6} пунктов`;
    appendListItems(section.querySelector('[data-more-items]'), items.slice(6));
  }
  target.append(section);
}

function renderVacancyReport(vacancy) {
  const report = cloneTemplate('report-template');
  const modelLabels = {
    'hr-ai-full': 'HR AI Full',
    'hr-ai-lite': 'HR AI Lite',
  };
  const sections = [
    ['Требования', vacancy.requirements],
    ['Будет плюсом', vacancy.preferred],
    ['Основные задачи', vacancy.responsibilities],
    ['Условия работы', vacancy.conditions],
  ];

  report.querySelector('[data-analysis-mode]').textContent =
    modelLabels[vacancy.analysisMode] || 'Исходные данные';
  report.querySelector('[data-title]').textContent = vacancy.title;
  report.querySelector('[data-company]').textContent = vacancy.company || 'Компания не указана';
  report.querySelector('[data-salary]').textContent = vacancy.salary || 'Не указано';
  report.querySelector('[data-experience]').textContent = vacancy.experience || 'Не указано';
  report.querySelector('[data-location]').textContent = vacancy.location || 'Не указано';
  report.querySelector('[data-created]').textContent = new Date(vacancy.createdAt).toLocaleString(
    'ru-RU',
  );
  report.querySelector('[data-report-heading]').textContent =
    vacancy.analysisMode === 'hr-ai-full' ? 'Расширенный отчёт' : 'Отчёт по вакансии';
  report.querySelector('[data-download]').href =
    `/api/vacancies/${encodeURIComponent(vacancy.id)}/report.docx`;
  report.querySelector('[data-analyze-hint]').hidden = Boolean(modelLabels[vacancy.analysisMode]);
  report.querySelector('[data-description]').textContent = vacancy.description;

  const sourceLink = report.querySelector('[data-source-link]');
  if (vacancy.url) {
    sourceLink.href = vacancy.url;
    sourceLink.textContent = vacancy.url;
    sourceLink.hidden = false;
    report.querySelector('[data-source-manual]').hidden = true;
  }

  const modelSelect = report.querySelector('[data-model]');
  const fullOption = modelSelect.querySelector('[value="full"]');
  fullOption.disabled = !window.hrAccount?.isSubscribed;
  if (fullOption.disabled) fullOption.textContent = 'HR AI Full · по подписке';
  modelSelect.value = window.hrAccount?.isSubscribed ? 'full' : 'lite';
  modelSelect.disabled = analysisPending;

  const analyzeButton = report.querySelector('[data-analyze]');
  analyzeButton.disabled = analysisPending;
  analyzeButton.textContent = analysisPending ? 'Анализ выполняется…' : 'Анализировать';
  analyzeButton.addEventListener('click', () => analyzeVacancy(vacancy.id, modelSelect.value));

  report.querySelector('[data-delete]').addEventListener('click', async () => {
    if (!confirm('Удалить вакансию и отчёт?')) return;
    try {
      await hrApi(`/api/vacancies/${vacancy.id}`, { method: 'DELETE' });
      selectedVacancyId = null;
      history.replaceState(null, '', location.pathname);
      await loadVacancies();
    } catch (error) {
      showMessage(error.message);
    }
  });

  const skills = report.querySelector('[data-skills]');
  for (const skill of vacancy.skills || []) {
    const tag = cloneTemplate('report-tag-template');
    tag.textContent = skill;
    skills.append(tag);
  }
  report.querySelector('[data-no-skills]').hidden = Boolean(vacancy.skills?.length);
  const sectionTarget = report.querySelector('[data-sections]');
  for (const [heading, items] of sections) renderReportSection(sectionTarget, heading, items);

  const missing = [];
  if (!vacancy.salary) missing.push('Зарплата не указана');
  if (!vacancy.experience) missing.push('Опыт не указан');
  if (!vacancy.location) missing.push('Местоположение не указано');
  if (!vacancy.requirements?.length) missing.push('Требования не выделены');
  if (!vacancy.responsibilities?.length) missing.push('Задачи не выделены');
  if (!vacancy.conditions?.length) missing.push('Условия не выделены');
  if (missing.length) {
    report.querySelector('[data-gaps]').hidden = false;
    appendListItems(report.querySelector('[data-gaps-list]'), missing);
  }
  if (vacancy.other?.length) {
    report.querySelector('[data-other]').hidden = false;
    appendListItems(report.querySelector('[data-other-list]'), vacancy.other);
  }

  report.querySelector('[data-copy]').addEventListener('click', async () => {
    const lines = [
      vacancy.title,
      vacancy.company,
      `Зарплата: ${vacancy.salary || 'не указана'}`,
      `Опыт: ${vacancy.experience || 'не указан'}`,
      `Местоположение: ${vacancy.location || 'не указано'}`,
    ];
    if (vacancy.skills?.length) lines.push(`Навыки: ${vacancy.skills.join(', ')}`);
    for (const [heading, items] of sections) {
      if (items?.length) lines.push(`${heading}:`, ...items.map((item) => `• ${item}`));
    }
    lines.push(`Источник: ${vacancy.url || 'ручной ввод'}`);
    try {
      await navigator.clipboard.writeText(lines.filter(Boolean).join('\n'));
      showMessage('Отчёт скопирован.');
    } catch {
      showMessage('Не удалось скопировать отчёт.');
    }
  });

  const statusSelect = report.querySelector('[data-status]');
  statusSelect.value = vacancy.status || 'open';
  const notesField = report.querySelector('[data-notes]');
  notesField.value = vacancy.notes || '';
  report.querySelector('[data-save]').addEventListener('click', async (event) => {
    const button = event.currentTarget;
    button.disabled = true;
    try {
      const updated = await hrApi(`/api/vacancies/${vacancy.id}/notes`, {
        method: 'PUT',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ status: statusSelect.value, notes: notesField.value }),
      });
      vacancies = vacancies.map((item) => (item.id === vacancy.id ? updated : item));
      showMessage('Изменения сохранены.');
      renderVacancies();
    } catch (error) {
      showMessage(error.message);
      button.disabled = false;
    }
  });
  document.querySelector('#report').replaceChildren(report);
}
