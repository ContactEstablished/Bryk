import { ref } from 'vue'

export type Theme = 'dark' | 'light'
const KEY = 'bryk.theme'

function read(): Theme {
  try {
    return localStorage.getItem(KEY) === 'light' ? 'light' : 'dark'
  } catch {
    return 'dark'
  }
}

const theme = ref<Theme>(read())

/** Applies the theme to <html>: data-theme drives the tokens, .dark drives shadcn's dark: variants. */
export function applyTheme(t: Theme = theme.value): void {
  const root = document.documentElement
  root.dataset.theme = t
  root.classList.toggle('dark', t === 'dark')
}

export function useTheme() {
  function setTheme(t: Theme) {
    theme.value = t
    try {
      localStorage.setItem(KEY, t)
    } catch {
      /* private mode: keep it in memory only */
    }
    applyTheme(t)
  }
  return { theme, setTheme }
}
