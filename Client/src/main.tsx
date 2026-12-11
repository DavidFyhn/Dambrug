import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import './index.css'
import { DammePage } from './pages/DammePage'

// TODO: replace with the logged-in user's dambrug id once login is done.
// For now this is the test farm "Testdambrug" (email test@dambrug.test).
const CURRENT_DAMBRUG_ID = 2

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <DammePage dambrugId={CURRENT_DAMBRUG_ID} />
  </StrictMode>,
)
