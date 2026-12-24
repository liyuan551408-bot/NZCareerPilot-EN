import { it, expect } from 'vitest'
import { calendar } from './calendar'
it('exports only pending tasks and protects calendar fields', () => {
  const now = new Date('2026-01-10T05:00:00Z')
  const step = {
    name: 'Review offer',
    delay: 1,
    due: now.toISOString(),
    done: false,
  }
  const data = calendar(
    [
      {
        jobId: 'test',
        updated: step.due,
        revision: 0,
        stage: 'Offer',
        steps: [step, { ...step, name: 'Private note', done: true }],
      },
    ],
    now,
  )
  expect(data).toContain('SUMMARY:Review offer')
  expect(data).toContain('BEGIN:VALARM')
  expect(data).not.toContain('Private note')
  expect(data).toContain('CLASS:PRIVATE')
})
