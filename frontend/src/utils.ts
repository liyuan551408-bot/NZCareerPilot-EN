import { createContext, useContext } from 'react'
export const Notice = createContext<(s: string) => void>(() => {})
export const useNotice = () => useContext(Notice)
export const date = (value: string) =>
  new Date(value).toLocaleDateString('en-NZ', {
    day: 'numeric',
    month: 'short',
    year: 'numeric',
  })
