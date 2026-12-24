import { day, type Plan } from './career'

export function calendar(plans: Plan[], now: Date) {
  const stamp = now.toISOString().replace(/[-:]/g, '').split('.')[0] + 'Z'
  const lines = [
    'BEGIN:VCALENDAR',
    'VERSION:2.0',
    'PRODID:-//NZ CareerPilot//Planner//EN',
  ]
  for (const p of plans) {
    p.steps.forEach((step, index) => {
      if (step.done) return
      const date = day(step.due).replaceAll('-', '')
      const name = step.name
        .replace(/\\/g, '\\\\')
        .replace(/[\r\n]+/g, ' ')
        .replace(/([,;])/g, '\\$1')
      lines.push(
        'BEGIN:VEVENT',
        'UID:' + p.jobId + '-' + p.stage + '-' + index + '@careerpilot.local',
        'DTSTAMP:' + stamp,
        'DTSTART;VALUE=DATE:' + date,
        'SUMMARY:' + name,
        'CLASS:PRIVATE',
        'TRANSP:TRANSPARENT',
        'DESCRIPTION:View your plan in NZ CareerPilot. Job reference ' +
          p.jobId.slice(0, 8),
        'BEGIN:VALARM',
        'TRIGGER:-PT6H',
        'ACTION:DISPLAY',
        'DESCRIPTION:CareerPilot task due tomorrow',
        'END:VALARM',
        'END:VEVENT',
      )
    })
  }
  return [...lines, 'END:VCALENDAR', ''].join('\r\n')
}
export function downloadPlan(plans: Plan[]) {
  const link = document.createElement('a')
  link.href = URL.createObjectURL(
    new Blob([calendar(plans, new Date())], {
      type: 'text/calendar;charset=utf-8',
    }),
  )
  link.download = 'CareerPilot.ics'
  link.click()
  setTimeout(() => URL.revokeObjectURL(link.href), 10000)
}
