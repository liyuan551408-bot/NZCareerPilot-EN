import { useState, type ReactNode } from 'react'
import { X } from 'lucide-react'
import * as Dialog from '@radix-ui/react-dialog'
import { motion, useReducedMotion } from 'motion/react'
export function Panel({
  title,
  close,
  children,
  small = false,
}: {
  title: string
  close: () => void
  children: ReactNode
  small?: boolean
}) {
  const reduce = useReducedMotion()
  const [origin] = useState(() => document.activeElement)
  return (
    <Dialog.Root
      open
      onOpenChange={(open) => {
        if (!open) close()
      }}
    >
      <Dialog.Portal>
        <Dialog.Overlay className="scrim" />
        <Dialog.Content
          asChild
          aria-describedby={undefined}
          onCloseAutoFocus={(event) => {
            if (
              origin instanceof HTMLElement &&
              origin.isConnected &&
              origin !== document.body
            ) {
              event.preventDefault()
              origin.focus({ preventScroll: true })
            }
          }}
        >
          <motion.section
            className={small ? 'panel modal' : 'panel'}
            initial={reduce ? false : { opacity: 0, x: small ? 0 : 48 }}
            animate={{ opacity: 1, x: 0 }}
            transition={{ type: 'spring', bounce: 0, duration: 0.32 }}
          >
            <div className="flex items-center justify-between gap-3">
              <Dialog.Title>{title}</Dialog.Title>
              <button className="icon" onClick={close} aria-label="Close">
                <X />
              </button>
            </div>
            {children}
          </motion.section>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  )
}
