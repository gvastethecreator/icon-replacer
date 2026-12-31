// The page is written in English. Each element with data-es also carries its Spanish text.
const link = document.getElementById("language");
const words = [...document.querySelectorAll("[data-es]")].map((element) => ({
  element,
  en: element.textContent,
  es: element.dataset.es,
}));
const pictures = [...document.querySelectorAll("[data-es-src]")].map((element) => ({
  element,
  en: { src: element.getAttribute("src"), alt: element.alt },
  es: { src: element.dataset.esSrc, alt: element.dataset.esAlt },
}));
const calm = matchMedia("(prefers-reduced-motion: reduce)");
const title = { en: document.title, es: "Icon Replacer: cambia los iconos de tus carpetas en Windows" };

const active = new Set();
function stopAnimations() {
  for (const animation of active) animation.cancel();
  active.clear();
}
calm.addEventListener("change", stopAnimations);

function remembered() {
  try {
    return localStorage.getItem("language");
  } catch {
    return null;
  }
}

function show(language, animate) {
  const previous = new Map();
  const changed = new Set();
  if (animate && !calm.matches) {
    for (const { element } of [...words, ...pictures, { element: link }]) {
      previous.set(element, element.getBoundingClientRect());
    }
  }
  stopAnimations();
  document.documentElement.lang = language;
  document.title = title[language];
  for (const { element, ...text } of words) {
    if (element.textContent !== text[language]) {
      element.textContent = text[language];
      changed.add(element);
    }
  }
  for (const { element, ...picture } of pictures) {
    element.alt = picture[language].alt;
    if (element.getAttribute("src") !== picture[language].src) {
      element.src = picture[language].src;
      changed.add(element);
    }
  }
  const next = language === "es" ? "en" : "es";
  link.textContent = next === "es" ? "Español" : "English";
  link.lang = link.hreflang = next;
  link.href = "?lang=" + next;
  changed.add(link);
  if (animate) link.scrollIntoView({ block: "nearest" });

  // Use each element's on-screen position, including a language change already in motion.
  for (const [element, before] of previous) {
    const after = element.getBoundingClientRect();
    const x = before.left - after.left;
    const y = before.top - after.top;
    if (!x && !y && !changed.has(element)) continue;
    const animation = element.animate(
      [
        { translate: `${x}px ${y}px`, opacity: changed.has(element) ? 0.25 : 1 },
        { translate: "0 0", opacity: 1 },
      ],
      { duration: 180, easing: "ease-out" },
    );
    active.add(animation);
    animation.onfinish = () => active.delete(animation);
  }
}

const requested = new URLSearchParams(location.search).get("lang");
const saved = [requested, remembered()].find((value) => value === "es" || value === "en");
const detected = navigator.language.split("-")[0].toLowerCase() === "es" ? "es" : "en";
show(saved ?? detected, false);

link.addEventListener("click", (event) => {
  if (event.ctrlKey || event.metaKey || event.shiftKey || event.altKey) return;
  event.preventDefault();
  const language = link.lang;
  show(language, true);
  if (requested !== null) {
    const url = new URL(location.href);
    url.searchParams.set("lang", language);
    history.replaceState(null, "", url);
  }
  try {
    localStorage.setItem("language", language);
  } catch {
    // Without storage the choice lasts until the page closes.
  }
});
