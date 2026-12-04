function cloneTemplate(templateId) {
  return document.querySelector(`#${templateId}`).content.firstElementChild.cloneNode(true);
}
