import { cleanup, fireEvent, render, screen } from '@testing-library/react'
import { afterEach, expect, it, vi } from 'vitest'
import { Button, Status, ErrorText } from './ui'
import type { Item } from './api'

afterEach(cleanup)

it('blocks duplicate submissions while saving', () => {
  const save = vi.fn()
  render(
    <Button busy onClick={save}>
      Save
    </Button>,
  )
  const button = screen.getByRole('button', { name: 'Save' })
  fireEvent.click(button)
  expect(button.getAttribute('aria-busy')).toBe('true')
  expect(save).not.toHaveBeenCalled()
})

it('provides a status menu without requiring drag gestures', () => {
  const item: Item = {
    id: 'test',
    status: 'Saved',
    title: 'Engineer',
    company: 'Test',
    location: 'NZ',
    description: 'Test only',
    salaryMin: null,
    salaryMax: null,
    sourceType: 'Manual',
    createdAt: '2026-12-01T00:00:00Z',
  }
  const change = vi.fn()
  render(<Status item={item} change={change} busy={false} />)
  const menu = screen.getByRole('combobox', { name: 'Status for Engineer' })
  expect(screen.getAllByRole('option')).toHaveLength(6)
  fireEvent.change(menu, { target: { value: 'Offer' } })
  expect(change).toHaveBeenCalledWith('Offer')
})

it('announces errors and removes the message on recovery', () => {
  const { rerender } = render(<ErrorText error={new Error('Save failed')} />)
  expect(screen.getByRole('alert').textContent).toBe('Save failed')
  rerender(<ErrorText />)
  expect(screen.queryByRole('alert')).toBeNull()
})
