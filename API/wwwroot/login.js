const authForm = document.querySelector('#auth-form');
const messageField = document.querySelector('#message');
const switchButton = document.querySelector('#switch');
const submitButton = document.querySelector('#submit');
let isRegisterMode = false;

switchButton.addEventListener('click', () => {
  isRegisterMode = !isRegisterMode;
  document.querySelector('#heading').textContent = isRegisterMode
    ? 'Создать аккаунт'
    : 'Вход в HR AI';
  switchButton.textContent = isRegisterMode ? 'Уже есть аккаунт? Войти' : 'Создать аккаунт';
  submitButton.textContent = isRegisterMode ? 'Зарегистрироваться' : 'Войти';
  document.querySelector('#name-label').hidden = !isRegisterMode;
  authForm.elements.fullName.required = isRegisterMode;
  authForm.elements.password.autocomplete = isRegisterMode ? 'new-password' : 'current-password';
  messageField.textContent = '';
});

authForm.addEventListener('submit', async (event) => {
  event.preventDefault();
  submitButton.disabled = true;
  messageField.textContent = '';
  try {
    const response = await fetch(`/api/auth/${isRegisterMode ? 'register' : 'login'}`, {
      method: 'POST',
      headers: { 'Content-Type': 'application/json' },
      body: JSON.stringify(Object.fromEntries(new FormData(authForm))),
    });
    const result = await response.json().catch(() => ({}));
    if (!response.ok) throw Error(result.error || `Ошибка ${response.status}`);
    const target = new URLSearchParams(location.search).get('return') || '/';
    const redirectUrl = new URL(target, location.origin);
    location.replace(
      redirectUrl.origin === location.origin &&
        !redirectUrl.pathname.startsWith('/login') &&
        !redirectUrl.pathname.startsWith('/api/')
        ? redirectUrl.pathname + redirectUrl.search
        : '/',
    );
  } catch (error) {
    messageField.textContent = error.message;
  } finally {
    submitButton.disabled = false;
  }
});
