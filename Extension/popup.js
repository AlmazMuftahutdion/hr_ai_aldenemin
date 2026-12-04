const button = document.querySelector('#scan'),
  status = document.querySelector('#status'),
  form = document.querySelector('#preview'),
  send = document.querySelector('#send');
let sourceUrl = '';
function tell(message, error = false) {
  status.className = error ? 'error' : '';
  status.textContent = message;
}
const loginForm = document.querySelector('#login-form'),
  logout = document.querySelector('#logout'),
  accountState = document.querySelector('#account-state');
let token = null;
const sessionStore = chrome.storage?.session;
async function request(path, method = 'GET', data) {
  let response;
  try {
    response = await fetch(HR_SERVER + path, {
      method,
      headers: {
        'Content-Type': 'application/json',
        ...(token ? { Authorization: 'Bearer ' + token } : {}),
      },
      ...(data ? { body: JSON.stringify(data) } : {}),
      credentials: 'omit',
    });
  } catch {
    throw new Error('API недоступен. Запустите HR AI.');
  }
  const body = await response.json().catch(() => ({}));
  if (response.status === 401) {
    await clearSession();
  }
  if (!response.ok) throw new Error(body.error || `Ошибка API: ${response.status}`);
  return body;
}
async function post(path, data) {
  const result = await request(path, 'POST', data);
  if (!result.id) throw Error('API не вернул идентификатор.');
  return result;
}
async function clearSession() {
  token = null;
  if (sessionStore) await sessionStore.remove('hrToken');
  loginForm.hidden = false;
  logout.hidden = true;
  button.disabled = true;
  accountState.textContent = 'Войдите в тот же аккаунт, что и на сайте.';
}
async function refreshAccount() {
  const account = await request('/api/account');
  loginForm.hidden = true;
  logout.hidden = false;
  button.disabled = false;
  accountState.textContent = `${account.login} · ${account.isSubscribed ? 'Full' : 'Free'} · ${account.vacancyCount}/${account.vacancyLimit}`;
}
loginForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  try {
    if (!sessionStore)
      throw new Error(
        'Расширение обновлено на диске, но Chrome ещё использует старые разрешения. Перезагрузите HR AI на странице chrome://extensions/ и повторите вход.',
      );
    const data = Object.fromEntries(new FormData(loginForm));
    const result = await request('/api/auth/login', 'POST', { ...data, extension: true });
    token = result.token;
    await sessionStore.set({ hrToken: token });
    loginForm.reset();
    await refreshAccount();
    tell('Аккаунт подключён.');
  } catch (error) {
    tell(error.message, true);
  }
});
logout.onclick = async () => {
  try {
    await request('/api/auth/logout', 'POST');
  } catch (error) {
    tell(error.message, true);
  } finally {
    await clearSession();
  }
};
(async () => {
  if (!sessionStore) {
    await clearSession();
    tell(
      'Перезагрузите расширение HR AI на странице chrome://extensions/, чтобы применить новые разрешения.',
      true,
    );
    return;
  }
  token = (await sessionStore.get('hrToken')).hrToken || null;
  if (token) {
    try {
      await refreshAccount();
    } catch (error) {
      await clearSession();
      tell(error.message, true);
    }
  } else await clearSession();
})().catch((error) => tell(error.message || 'Не удалось открыть сессию расширения.', true));
document.querySelector('a[href^="http://localhost"]').href = HR_SERVER + '/';

button.addEventListener('click', async () => {
  button.disabled = true;
  form.hidden = true;
  sourceUrl = '';
  tell('Сканируем страницу…');
  try {
    const [tab] = await chrome.tabs.query({ active: true, currentWindow: true });
    const url = new URL(tab?.url || 'about:blank');
    if (!['http:', 'https:'].includes(url.protocol))
      throw new Error('Откройте обычную веб-страницу с вакансией.');
    if (url.hostname === 'localhost' || url.hostname === '127.0.0.1' || url.hostname === '[::1]')
      throw new Error('Откройте сайт с вакансией, а не сам HR AI.');
    const isHhPage = url.hostname === 'hh.ru' || url.hostname.endsWith('.hh.ru');
    if (isHhPage && !/^\/vacancy\/\d+\/?$/.test(url.pathname))
      throw new Error('Откройте конкретную вакансию HH.ru, а не список.');
    const [found] = await chrome.scripting.executeScript({
      target: { tabId: tab.id },
      func: scanVacancy,
    });
    const result = found?.result;
    if (!result?.data) throw new Error('Не удалось прочитать страницу.');
    form.reset();
    sourceUrl = result.data.url;
    for (const field of ['title', 'company', 'salary', 'experience', 'location', 'description'])
      form.elements[field].value = result.data[field] || '';
    form.elements.skills.value = result.data.skills.join(', ');
    document.querySelector('#method').textContent =
      'Способ: ' +
      result.method +
      (result.multipleJobs ? ' · Найдено несколько вакансий. Оставьте только одну.' : '') +
      (result.truncated ? ' · Текст сокращён до 60 000 символов.' : '');
    document.querySelector('#source').textContent = sourceUrl;
    form.hidden = false;
    tell('Проверьте и при необходимости исправьте извлечённые данные.');
  } catch (error) {
    tell(error.message || 'Не удалось прочитать страницу.', true);
  } finally {
    button.disabled = !token;
  }
});
form.addEventListener('submit', async (event) => {
  event.preventDefault();
  if (!sourceUrl || !form.reportValidity()) return;
  button.disabled = true;
  send.disabled = true;
  tell('Сохраняем вакансию…');
  try {
    const fields = new FormData(form);
    const data = { url: sourceUrl };
    for (const key of ['title', 'company', 'salary', 'experience', 'location', 'description'])
      data[key] = String(fields.get(key) || '').trim();
    data.skills = String(fields.get('skills') || '')
      .split(',')
      .map((skill) => skill.trim())
      .filter(Boolean)
      .slice(0, 100)
      .map((skill) => skill.slice(0, 500));
    if (!data.title || !data.description) throw new Error('Введите название и описание.');
    const report = await post('/api/vacancies', data);
    await chrome.tabs.create({
      url: HR_SERVER + '/?id=' + encodeURIComponent(report.id) + '&scan=1',
    });
    await refreshAccount();
    tell('Готово.');
  } catch (error) {
    tell(error.message, true);
  } finally {
    button.disabled = !token;
    send.disabled = !token;
  }
});
