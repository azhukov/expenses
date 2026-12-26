import '@testing-library/jest-dom/vitest'
import { configure } from '@testing-library/react'

// How long `findBy` and `waitFor` wait. A file's first render can take two seconds on a busy machine,
// and the default of one then fails a screen that is right. Below Vitest's own five, so that what is
// missing is still what gets reported.
configure({ asyncUtilTimeout: 4000 })

// The shared button styles are global (main.tsx loads them), and screens compose them by name, so
// the touch-target assertions only see a button's size if the sheet is in the document.
import '../styles/buttons.css'

// The typeface the app loads in main.tsx, so the stylesheets under test see the same cascade.
import '@fontsource/atkinson-hyperlegible-next/400.css'
import '@fontsource/atkinson-hyperlegible-next/700.css'

// What `/config.js` would have set in a served page. No test reaches it: fetch is always stubbed.
window.__EXPENSES_CONFIG__ = { apiUrl: 'http://ledger.test:9000' }
