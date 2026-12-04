function scanVacancy() {
  const normalizeText = (value) =>
    typeof value === 'string'
      ? value
          .replace(/\u00a0/g, ' ')
          .replace(/\r/g, '')
          .split('\n')
          .map((line) => line.trim())
          .filter(Boolean)
          .join('\n')
      : '';
  const isVisible = (element) =>
    element && element.getClientRects().length && getComputedStyle(element).visibility !== 'hidden';
  const findVisibleText = (...selectors) => {
    for (const selector of selectors) {
      for (const element of document.querySelectorAll(selector)) {
        if (isVisible(element)) {
          const text = normalizeText(element.innerText);
          if (text) return text;
        }
      }
    }
    return '';
  };

  const hostname = location.hostname.toLowerCase();
  const isHhVacancy = hostname === 'hh.ru' || hostname.endsWith('.hh.ru');
  const isDoskaVacancy = hostname === 'doska.fi' || hostname.endsWith('.doska.fi');
  const htmlToText = (value) => {
    if (typeof value !== 'string') return '';
    const parsedDocument = new DOMParser().parseFromString(value, 'text/html');
    parsedDocument
      .querySelectorAll('script,style,template,noscript')
      .forEach((element) => element.remove());
    parsedDocument.querySelectorAll('br').forEach((element) => element.replaceWith('\n'));
    parsedDocument
      .querySelectorAll('p,div,li,h1,h2,h3,h4')
      .forEach((element) => element.append('\n'));
    return normalizeText(parsedDocument.body.textContent);
  };

  const jobPostings = [];
  function collectJobPostings(value, depth = 0) {
    if (!value || typeof value !== 'object' || depth > 20) return;
    if (Array.isArray(value)) {
      value.forEach((item) => collectJobPostings(item, depth + 1));
      return;
    }
    if (
      [value['@type']]
        .flat()
        .some((type) => typeof type === 'string' && /(^|[/#])JobPosting$/.test(type))
    )
      jobPostings.push(value);
    for (const nestedValue of Object.values(value)) {
      if (nestedValue && typeof nestedValue === 'object') {
        collectJobPostings(nestedValue, depth + 1);
      }
    }
  }
  for (const script of document.querySelectorAll('script[type="application/ld+json"]')) {
    try {
      collectJobPostings(JSON.parse(script.textContent));
    } catch {
      // Ignore invalid JSON-LD and continue with visible page content.
    }
  }

  const heading = findVisibleText('[data-qa="vacancy-title"]', 'main h1', 'article h1', 'h1');
  const matchingPostings = jobPostings.filter(
    (posting) => heading && normalizeText(posting.title).toLowerCase() === heading.toLowerCase(),
  );
  const jobPosting =
    jobPostings.length === 1
      ? jobPostings[0]
      : matchingPostings.length === 1
        ? matchingPostings[0]
        : {};
  const selectedText = normalizeText(window.getSelection()?.toString());

  function extractContent(element) {
    if (!isVisible(element)) return '';
    const textParts = [];
    function walkNode(node) {
      if (node.nodeType === 3) {
        textParts.push(node.nodeValue);
        return;
      }
      if (
        node.nodeType !== 1 ||
        !isVisible(node) ||
        node.matches(
          'nav,header,footer,aside,form,button,script,style,noscript,template,iframe,[hidden],[aria-hidden="true"],[role="navigation"],[role="banner"],[role="contentinfo"]',
        )
      )
        return;
      const isBlock =
        /^(P|DIV|LI|H[1-6]|BR|TR|SECTION|ARTICLE|MAIN|TABLE|UL|OL|DD|DT|BLOCKQUOTE)$/.test(
          node.tagName,
        );
      if (isBlock) textParts.push('\n');
      for (const child of node.childNodes) walkNode(child);
      if (isBlock) textParts.push('\n');
    }
    walkNode(element);
    return normalizeText(textParts.join(''));
  }

  let description = '';
  let extractionMethod = '';
  if (selectedText) {
    description = selectedText;
    extractionMethod = 'Выделенный текст';
  } else if (isHhVacancy && (description = findVisibleText('[data-qa="vacancy-description"]'))) {
    extractionMethod = 'HH.ru';
  } else if (jobPosting.description && (description = htmlToText(jobPosting.description))) {
    extractionMethod = 'JSON-LD JobPosting';
  } else {
    const selectors = [
      '[itemprop="description"]',
      '[data-testid="job-description"]',
      '#job-description',
      '#jobDescriptionText',
      '.job-description',
      '.vacancy-description',
    ];
    if (isDoskaVacancy)
      selectors.push(
        '.post-description',
        '.post-text',
        '.post-content',
        '.post-body',
        '.post_description',
        '.post_text',
        '#post-description',
        '#post-text',
        '#post-content',
        '#post_body',
      );
    for (const selector of selectors) {
      const element = document.querySelector(selector);
      const extractedText = extractContent(element);
      if (extractedText.length >= 25) {
        description = extractedText;
        extractionMethod = isDoskaVacancy ? 'Doska.fi · эвристика' : 'Блок описания';
        break;
      }
    }
    if (!description) {
      const blocks = [...document.querySelectorAll('main,article,[role="main"],#content,.content')]
        .map((element) => ({ element, text: extractContent(element) }))
        .filter((block) => block.text.length >= 25);
      const mainHeading = document.querySelector('h1');
      const nearHeading = blocks.filter(
        (block) => mainHeading && block.element.contains(mainHeading),
      );
      const candidates = nearHeading.length ? nearHeading : blocks;
      candidates.sort((first, second) => second.text.length - first.text.length);
      description = candidates[0]?.text || extractContent(document.body);
      extractionMethod = 'Общий текст страницы · проверьте';
    }
  }

  const metaTitle = document.querySelector('meta[property="og:title"]')?.content;
  const title =
    (isHhVacancy ? findVisibleText('[data-qa="vacancy-title"]') : '') ||
    normalizeText(jobPosting.title) ||
    heading ||
    normalizeText(metaTitle) ||
    normalizeText(document.title);
  const asScalar = (value) =>
    typeof value === 'string' || typeof value === 'number' ? String(value) : '';
  function formatSalary(salary) {
    if (typeof salary === 'string') return normalizeText(salary);
    if (!salary || typeof salary !== 'object') return '';
    const salaryValue = salary.value ?? salary;
    const minimum = asScalar(salaryValue.minValue);
    const maximum = asScalar(salaryValue.maxValue);
    const fixedValue = asScalar(salaryValue.value) || asScalar(salaryValue);
    const amount =
      fixedValue ||
      (minimum && maximum
        ? `${minimum}–${maximum}`
        : minimum
          ? `от ${minimum}`
          : maximum
            ? `до ${maximum}`
            : '');
    return amount
      ? [amount, asScalar(salary.currency), asScalar(salaryValue.unitText)]
          .filter(Boolean)
          .join(' ')
      : '';
  }
  const places = [jobPosting.jobLocation || []]
    .flat()
    .map((place) => {
      const address = place?.address || {};
      return typeof address === 'string'
        ? address
        : [address.addressLocality, address.addressRegion, address.addressCountry]
            .map(asScalar)
            .filter(Boolean)
            .join(', ');
    })
    .filter(Boolean);
  const skills = [
    ...new Set(
      [
        ...(isHhVacancy
          ? [
              ...document.querySelectorAll(
                '[data-qa="skills-element"], [data-qa="vacancy-skill"], [data-qa="bloko-tag__text"]',
              ),
            ]
              .filter(isVisible)
              .map((element) => normalizeText(element.innerText))
          : []),
        ...[jobPosting.skills || []]
          .flat()
          .filter((skill) => typeof skill === 'string')
          .map(normalizeText),
      ].filter(Boolean),
    ),
  ]
    .slice(0, 100)
    .map((skill) => skill.slice(0, 500));

  const sourceUrl = new URL(location.href);
  sourceUrl.hash = '';
  sourceUrl.username = '';
  sourceUrl.password = '';
  for (const key of [...sourceUrl.searchParams.keys()]) {
    if (
      /^(utm_.*|hhtm.*|searchRid|gclid|fbclid|token|access_token|auth|session|sessionid|api_key|key|password|signature)$/i.test(
        key,
      )
    ) {
      sourceUrl.searchParams.delete(key);
    }
  }
  if (isHhVacancy || isDoskaVacancy) {
    sourceUrl.search = '';
    sourceUrl.pathname = sourceUrl.pathname.replace(/\/$/, '');
  }

  return {
    method: extractionMethod,
    multipleJobs: jobPostings.length > 1 && !Object.keys(jobPosting).length,
    truncated: description.length > 60000,
    data: {
      title: title.slice(0, 300),
      company: (
        findVisibleText(
          '[data-qa="vacancy-company-name"]',
          '[data-qa="vacancy-company"]',
          '[itemprop="hiringOrganization"]',
        ) || normalizeText(jobPosting.hiringOrganization?.name)
      ).slice(0, 300),
      salary: (
        findVisibleText(
          '[data-qa="vacancy-salary"]',
          '[data-qa="vacancy-salary-compensation-type-net"]',
          '[data-qa="vacancy-salary-compensation-type-gross"]',
          '[itemprop="baseSalary"]',
        ) || formatSalary(jobPosting.baseSalary)
      ).slice(0, 300),
      experience: (
        findVisibleText('[data-qa="vacancy-experience"]', '[data-qa="vacancy-view-experience"]') ||
        normalizeText(jobPosting.experienceRequirements) ||
        (jobPosting.experienceRequirements?.monthsOfExperience != null
          ? `${jobPosting.experienceRequirements.monthsOfExperience} мес.`
          : '')
      ).slice(0, 300),
      location: (
        findVisibleText(
          '[data-qa="vacancy-view-location"]',
          '[data-qa="vacancy-view-raw-address"]',
        ) || places.join('; ')
      ).slice(0, 300),
      url: sourceUrl.href,
      description: description.slice(0, 60000),
      skills,
    },
  };
}
