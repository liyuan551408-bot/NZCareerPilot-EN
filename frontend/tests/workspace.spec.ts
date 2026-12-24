import { test, expect, type Page } from '@playwright/test'

async function fixture(page: Page) {
  let jobs: Record<string, unknown>[] = []
  let stage = 'Saved',
    displayName = 'Test User',
    log: string[] = []
  const date = '2026-12-01T05:20:00Z'
  const jobId = '04de506e-f737-4d1b-a87c-95e888063016'
  await page.route('**/api/v1/**', async (route) => {
    const req = route.request(),
      path = req.url().split('/api/v1/')[1],
      payload = req.postDataJSON(),
      method = req.method()
    const ok = (json: unknown) => route.fulfill({ json })
    if (path === 'auth/register')
      return route.fulfill({
        status: 202,
        json: { confirmationRequired: true },
      })
    if (path === 'auth/login' || path === 'auth/refresh')
      return ok({
        accessToken: 'test',
        refreshToken: 'test-refresh',
        expiresIn: 3600,
      })
    expect(req.headers().authorization).toBe('Bearer test')
    if (path === 'auth/me') {
      if (method === 'PUT') displayName = payload.displayName
      return ok({ id: 'test', email: 'demo@example.test', displayName })
    }
    if (path === 'applications')
      return ok(jobs.map(() => ({ jobId, status: stage, updatedAt: date })))
    if (path === 'career/plans') return ok([])
    if (path === 'matches/recommended-jobs') return ok([])
    if (path === 'activities')
      return ok(
        log.map((status, i) => ({
          jobId,
          id: String(i),
          status,
          occurredAt: date,
        })),
      )
    if (path === 'applications/' + jobId + '/status') {
      stage = payload.status
      log.unshift(stage)
      return ok({ jobId, status: stage, updatedAt: date })
    }
    if (path === 'jobs' && method === 'GET') return ok(jobs)
    if (path === 'jobs' && method === 'POST') {
      jobs = [{ ...payload, id: jobId, createdAt: date, sourceType: 'Manual' }]
      log = ['Saved']
      return route.fulfill({ status: 201, json: jobs[0] })
    }
    if (path === 'jobs/' + jobId) {
      if (method === 'DELETE') {
        jobs = []
        log = []
        return route.fulfill({ status: 204 })
      }
      if (method === 'PUT') jobs[0] = { ...jobs[0], ...payload }
      return ok(jobs[0])
    }
    throw Error(path)
  })
}
async function signIn(page: Page) {
  await page.goto('/login')
  await page.getByLabel('Email address').fill('demo@example.test')
  await page
    .getByLabel('Password', { exact: true })
    .fill('example-test-password')
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByText('Save your first opportunity')).toBeVisible()
}
test.beforeEach(async ({ page }) => {
  await fixture(page)
})
test('protected routes, validation and email confirmation', async ({
  page,
}) => {
  await page.goto('/jobs')
  await expect(page).toHaveURL(/login$/)
  await page.getByText('Create account').click()
  await expect(
    page.getByRole('heading', { name: 'Create your account' }),
  ).toBeVisible()
  await page.getByLabel('Email address').fill('demo@example.test')
  await page
    .getByLabel('Password', { exact: true })
    .fill('example-test-password')
  await page.getByLabel('Confirm password').fill('incorrect')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText('Passwords do not match.')).toBeVisible()
  await page.getByLabel('Confirm password').fill('example-test-password')
  await page.getByRole('button', { name: 'Create account' }).click()
  await expect(page.getByText('Check your email')).toBeVisible()
})
test('single refresh for concurrent 401 responses, profile and logout', async ({
  page,
}) => {
  let refreshed = 0
  await page.route('**/api/v1/**', async (route) => {
    if (route.request().url().endsWith('/refresh')) {
      refreshed++
      return route.fallback()
    }
    if (
      !refreshed &&
      route
        .request()
        .url()
        .match(/\/(applications|jobs|activities)$/)
    )
      return route.fulfill({ status: 401 })
    return route.fallback()
  })
  await signIn(page)
  expect(refreshed).toBe(1)
  await page.getByRole('link', { name: 'Profile' }).click()
  await page.getByLabel('Display name').fill('Alex')
  await page.getByText('Save changes').click()
  await expect(page.getByText('Profile saved')).toBeVisible()
  await page.getByRole('button', { name: 'Sign out' }).click()
  await expect(page).toHaveURL(/login$/)
})
test('server error, retry, and appearance', async ({ page }) => {
  await page.route('**/api/v1/auth/login', (route) =>
    route.fulfill({ status: 401 }),
  )
  await page.goto('/login')
  await page.getByLabel('Appearance').selectOption('Dark')
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'Dark')
  await page.getByLabel('Email address').fill('demo@example.test')
  await page.getByLabel('Password', { exact: true }).fill('test')
  await page.getByRole('button', { name: 'Sign in' }).click()
  await expect(page.getByRole('alert')).toContainText('Check your email')
})
for (const width of [375, 1440]) {
  test('job workflow ' + width, async ({ page }) => {
    const errors: string[] = []
    page.on('pageerror', (e) => errors.push(e.message))
    await page.setViewportSize({ width, height: 880 })
    await page.emulateMedia({
      colorScheme: width === 375 ? 'dark' : 'light',
      reducedMotion: 'reduce',
    })
    const check = async (name: string) => {
      await expect
        .poll(() => page.locator('html').evaluate((el) => el.scrollWidth))
        .toBeLessThanOrEqual(width)
      if (process.env.SNAP)
        await page.screenshot({
          path: process.env.SNAP + '/' + name + width + '.png',
          fullPage: true,
        })
    }
    await signIn(page)
    await check('empty')
    await page.getByRole('link', { name: 'Add job' }).first().click()
    await page.getByLabel('Job title').fill('Test developer')
    await page.getByLabel('Company', { exact: true }).fill('Example Ltd')
    await page.getByLabel('Location', { exact: true }).fill('Auckland')
    await page.getByLabel('Description').fill('Test role')
    await page.getByLabel('Minimum salary').fill('80000')
    await page.getByLabel('Maximum salary').fill('60000')
    await page.getByText('Save job').click()
    await expect(
      page.getByText('Minimum salary cannot exceed maximum salary.'),
    ).toBeVisible()
    await page.getByLabel('Maximum salary').fill('90000')
    await page.getByText('Save job').click()
    await page.getByText('Edit job').click()
    await page.getByLabel('Job title').fill('Software Engineer')
    await page.getByText('Save changes').click()
    const picker = page
      .getByRole('dialog')
      .getByLabel('Status for Software Engineer')
    await page.route(
      '**/applications/*/status',
      (route) => route.fulfill({ status: 409 }),
      { times: 1 },
    )
    await picker.selectOption('Interview')
    await expect(page.getByRole('alert')).toContainText('This job changed')
    await expect(picker).toHaveValue('Saved')
    await picker.selectOption('Applied')
    await expect(
      page.getByRole('dialog').getByText('Applied', { exact: true }).first(),
    ).toBeVisible()
    await page.keyboard.press('Escape')
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await expect(page).toHaveURL(/\/jobs$/)
    await page.getByLabel('Search jobs').fill('nonexistent')
    await page.getByText('Clear filters').click()
    await check('list')
    await page.getByLabel('Board view').click()
    await expect(page.locator('.tile')).toBeVisible()
    await check('board')
    if (width > 800) {
      const handle = await page
        .getByLabel('Drag Software Engineer')
        .boundingBox()
      const target = await page.locator('.column').nth(2).boundingBox()
      await page.mouse.move(handle!.x + 8, handle!.y + 8)
      await page.mouse.down()
      await page.mouse.move(target!.x + 60, target!.y + 130, { steps: 15 })
      await page.mouse.up()
      await expect(
        page.locator('.column').nth(2).locator('.tile'),
      ).toBeVisible()
    }
    await page.getByRole('link', { name: 'Dashboard' }).click()
    await expect(page.getByText('Latest activity')).toBeVisible()
    await check('dash')
    await page.locator('.jobRow').first().click()
    await page.getByText('Delete', { exact: true }).click()
    await page.getByRole('button', { name: 'Delete job' }).click()
    await expect(page.getByText('Save your first opportunity')).toBeVisible()
    expect(errors).toEqual([])
  })
}
import AxeBuilder from '@axe-core/playwright'
test('tablet layout and automated accessibility checks', async ({ page }) => {
  await page.setViewportSize({ width: 820, height: 1000 })
  const check = async () => {
    const result = await new AxeBuilder({ page })
      .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
      .analyze()
    expect(
      result.violations.map((v) => [v.id, v.nodes.map((n) => n.target)]),
    ).toEqual([])
    expect(
      await page.locator('html').evaluate((el) => el.scrollWidth),
    ).toBeLessThanOrEqual(820)
  }
  await page.goto('/login')
  await check()
  await signIn(page)
  await check()
  await page.getByRole('link', { name: 'Jobs', exact: true }).click()
  await expect(page.getByLabel('Search jobs')).toBeVisible()
  await check()
})

for (const width of [375, 1440]) {
  test('CV upload, review, history and deletion ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await page.emulateMedia({
      colorScheme: width === 375 ? 'dark' : 'light',
      reducedMotion: 'reduce',
    })
    const createdAt = '2026-12-22T12:00:00Z'
    const template = {
      id: 'v1',
      resumeId: 'resume',
      fileName: 'Graduate CV.pdf',
      number: 1,
      createdAt,
      reviewedAt: null as string | null,
      originalText:
        'Education\nBSc in Computer Science\n\nSkills\nC#, TypeScript',
      education: 'BSc in Computer Science',
      experience: '',
      projects: '',
      skills: 'C#, TypeScript',
    }
    let versions: (typeof template)[] = []
    let aiCalls = 0
    await page.route('**/api/v1/resume**', async (route) => {
      const request = route.request(),
        path = request.url().split('/api/v1/')[1]
      const ok = (json: unknown) => route.fulfill({ json })
      expect(request.headers().authorization).toBe('Bearer test')
      if (path === 'resume-versions/parsing')
        return ok({
          available: width > 400,
          provider: 'Zhipu',
          model: 'glm-4-flash',
        })
      if (path === 'resume-versions/v1/parsing') {
        expect(request.postDataJSON()).toEqual({
          consent: true,
          provider: 'Zhipu',
          model: 'glm-4-flash',
        })
        aiCalls++
        return ok({
          education: 'BSc in Computer Science',
          experience: '',
          projects: '',
          skills: 'C#, TypeScript',
        })
      }
      if (request.method() === 'POST') {
        expect(request.headers()['content-type']).toContain(
          'multipart/form-data; boundary=',
        )
        expect(request.postDataBuffer()?.toString()).toContain('name="file"')
        const n = versions.length + 1
        versions.unshift({ ...template, id: 'v' + n, number: n })
        return ok(versions[0])
      }
      if (request.method() === 'DELETE') {
        versions = []
        return route.fulfill({ status: 204 })
      }
      if (path === 'resumes')
        return ok(
          versions.length
            ? [
                {
                  id: 'resume',
                  name: 'Graduate CV',
                  updatedAt: createdAt,
                  latestVersion: versions.length,
                },
              ]
            : [],
        )
      if (path.endsWith('/versions')) return ok(versions)
      const selected = versions.find((v) => v.id === path.split('/')[1])!
      if (request.method() === 'PUT')
        Object.assign(selected, request.postDataJSON(), {
          reviewedAt: createdAt,
        })
      return ok(selected)
    })
    await signIn(page)
    await page.getByRole('link', { name: 'CVs', exact: true }).click()
    await page.getByRole('button', { name: 'Upload CV' }).click()
    const file = page.getByLabel('Choose CV')
    await file.setInputFiles({
      name: 'test.txt',
      mimeType: 'text/plain',
      buffer: Buffer.from('test'),
    })
    await expect(page.getByRole('alert')).toContainText('PDF or DOCX')
    const upload = async () => {
      await file.setInputFiles({
        name: 'Graduate CV.pdf',
        mimeType: 'application/pdf',
        buffer: Buffer.from('%PDF-test'),
      })
      await page.getByRole('button', { name: 'Upload and review' }).click()
      await expect(page.getByRole('dialog')).toHaveCount(0)
    }
    await upload()
    await expect(page.getByLabel('Technical skills')).toHaveValue(
      'C#, TypeScript',
    )
    await page.getByLabel('Technical skills').fill('C#, TypeScript, SQL')
    const ai = page.getByRole('button', { name: 'AI review' })
    await ai.click()
    const dialog = page.getByRole('dialog')
    if (width > 400) {
      await dialog.getByText('Cancel').click()
      expect(aiCalls).toBe(0)
      await ai.click()
      await expect(dialog.getByText('Model · glm-4-flash')).toBeVisible()
      await dialog.getByText('Send text to Zhipu').click()
      const apply = dialog.getByText('Apply selected to draft')
      await expect(apply).toBeDisabled()
      await dialog.getByLabel('Replace Technical skills').check()
      if (process.env.SNAP)
        await page.screenshot({ path: process.env.SNAP + '/ai-review.png' })
      await apply.click()
      await expect(page.getByLabel('Technical skills')).toHaveValue(
        'C#, TypeScript',
      )
      expect(versions[0].reviewedAt).toBeNull()
      expect(aiCalls).toBe(1)
      await page.getByLabel('Technical skills').fill('C#, TypeScript, SQL')
    } else {
      await dialog.getByText('Continue manually').click()
      expect(aiCalls).toBe(0)
      await expect(page.getByLabel('Technical skills')).toHaveValue(
        'C#, TypeScript, SQL',
      )
    }
    await page.getByRole('button', { name: 'Save review' }).click()
    await expect(page.getByText(/Reviewed /)).toBeVisible()
    const chunk = {
      sequence: 1,
      section: 'Technical skills',
      source: 'Skills',
      line: 1,
      start: 0,
      end: 19,
      text: 'C#, TypeScript, SQL',
    }
    let built = false,
      asked = false
    const settings = {
      provider: 'Zhipu',
      model: 'embedding-3',
      generationModel: 'glm-4-flash',
      dimensions: 1024,
      available: true,
    }
    await page.route('**/knowledge/providers', (route) =>
      route.fulfill({ json: settings }),
    )
    await page.route('**/resume-versions/v1/chunks/preview', (route) =>
      route.fulfill({ json: { sourceHash: 'fixture', chunks: [chunk] } }),
    )
    await page.route('**/resume-versions/v1/knowledge', (route) =>
      route.fulfill({
        json: built
          ? {
              activeId: 'i',
              latest: {
                id: 'i',
                total: 1,
                completed: 1,
                status: 'Ready',
                compatible: true,
              },
            }
          : { activeId: null, latest: null },
      }),
    )
    await page.route('**/resume-versions/v1/indexing', (route) => {
      expect(route.request().postDataJSON()).toMatchObject({
        consent: true,
        sourceHash: 'fixture',
        provider: 'Zhipu',
        dimensions: 1024,
      })
      built = true
      return route.fulfill({ json: 'i' })
    })
    await page.route('**/resume-versions/v1/ask', (route) => {
      expect(route.request().postDataJSON()).toMatchObject({
        consent: true,
        indexId: 'i',
        generationModel: 'glm-4-flash',
      })
      asked = true
      return route.fulfill({
        json: {
          text: 'Technical skills [1]\n' + chunk.text,
          citations: [1],
          sources: [{ chunk, score: 0.77 }],
        },
      })
    })
    const press = (name: string) =>
      page.getByRole('button', { name, exact: true }).click()
    await press('Knowledge Base')
    await press('Build Knowledge Base')
    expect(built).toBe(false)
    await press('Send to Zhipu')
    await expect(page.getByText('Ready', { exact: true })).toBeVisible()
    await page.getByLabel('Question').fill('Which technical skills are listed?')
    await press('Ask AI')
    expect(asked).toBe(false)
    await press('Send to Zhipu')
    await page.getByText('· Cited').click()
    await expect(page.getByText(/Cosine 0.770/)).toBeVisible()
    await page.keyboard.press('Home')
    await expect
      .poll(() => page.locator('html').evaluate((el) => el.scrollTop))
      .toBe(0)
    expect(
      await page.locator('html').evaluate((el) => el.scrollWidth),
    ).toBeLessThanOrEqual(width)
    if (process.env.SNAP)
      await page.screenshot({
        path: process.env.SNAP + '/kb' + width + '.png',
        fullPage: true,
      })
    await page.route('**/resume-versions/v1/search', (route) => {
      expect(route.request().postDataJSON()).toMatchObject({
        question: 'Which technical skills are listed?',
        indexId: 'i',
        consent: true,
      })
      return route.fulfill({ json: [{ chunk, score: 0.81 }] })
    })
    await press('Search passages')
    await press('Send to Zhipu')
    await expect(page.getByText('· Cited')).toHaveCount(0)
    await page.locator('.kbSource summary').last().click()
    await expect(page.getByText(/Cosine 0.810/)).toBeVisible()
    await press('CV review')
    await page.getByRole('button', { name: 'New version' }).click()
    await upload()
    await expect(page.getByLabel('CV version')).toHaveValue('v2')
    await expect(page.getByLabel('Technical skills')).toHaveValue(
      'C#, TypeScript',
    )
    await page.getByLabel('CV version').selectOption('v1')
    await expect(page.getByLabel('Technical skills')).toHaveValue(
      'C#, TypeScript, SQL',
    )
    expect(
      await page.locator('html').evaluate((el) => el.scrollWidth),
    ).toBeLessThanOrEqual(width)
    if (process.env.SNAP)
      await page.screenshot({
        path: process.env.SNAP + '/cv' + width + '.png',
        fullPage: true,
      })
    await page.getByRole('button', { name: 'Delete', exact: true }).click()
    await page.getByRole('button', { name: 'Delete CV' }).click()
    await expect(page.getByText('Upload your first CV')).toBeVisible()
  })
}

for (const width of [375, 768, 1440]) {
  test('match report and permission ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await page.emulateMedia({
      colorScheme: width === 375 ? 'dark' : 'light',
      reducedMotion: 'reduce',
    })
    await signIn(page)
    await page.getByRole('link', { name: 'Add job' }).first().click()
    const job = {
      title: 'Software Engineer',
      company: 'Example Ltd',
      location: 'Auckland',
      description: 'Required: C# and SQL. Preferred: Docker.',
    }
    for (const [label, value] of [
      ['Job title', job.title],
      ['Company', job.company],
      ['Location', job.location],
      ['Description', job.description],
    ])
      await page.getByLabel(label, { exact: true }).fill(value)
    await page.getByText('Save job').click()
    const start = page.getByRole('link', { name: 'Analyze Match' })
    await expect(start).toBeVisible()
    const jobId = page.url().split('/jobs/')[1].split('?')[0]
    const createdAt = '2026-12-01T05:20:00Z'
    const authorization = {
      consentGiven: false,
      provider: 'Zhipu',
      model: 'embedding-3',
      generationModel: 'glm-4-flash',
      dimensions: 1024,
      indexId: 'ix',
      versionId: 'v',
      jobHash: 'j',
      sourceHash: 'c',
      profileHash: 'p',
    }
    const chunk = {
      sequence: 1,
      section: 'Projects',
      line: 1,
      source: 'Projects',
      start: 0,
      end: 24,
      text: 'Built a C# API with SQL.',
    }
    const requirements = ['C#', 'SQL', 'Docker'].map((term, i) => ({
      id: i + 1,
      term,
      quote: job.description,
      offset: job.description.indexOf(term),
      kind: 'Technical Skills',
      required: i < 2,
    }))
    const report = {
      id: 'r',
      jobId,
      title: job.title,
      version: 1,
      status: 'Completed',
      createdAt,
      finishedAt: createdAt,
      error: null,
      authorization: { ...authorization, consentGiven: true },
      result: {
        job: { ...job, jobType: 'Unknown', requirements },
        score: 80,
        eligibility: 'Not specified',
        dimensions: [
          'Technical Skills',
          'Work Experience',
          'Project Experience',
          'Education',
        ].map((name, i) => ({
          name,
          score: i ? null : 80,
          weight: [40, 25, 20, 15][i],
        })),
        decisions: requirements.map((r) => ({
          requirement: r.id,
          status: r.required ? 'Matched' : 'No Evidence',
          reason: 'Synthetic fixture',
          evidence: r.required ? { chunk, score: 0.7 } : null,
        })),
        gaps: [
          {
            requirement: 3,
            action: 'Check existing evidence.',
            priority: 'Low',
            steps: ['Practise Docker.'],
          },
        ],
        advice: {
          recommendation: 'Worth applying',
          improvements: ['Show the API project.'],
          questions: ['How did you use SQL?'],
          projects: [1],
        },
        rules: {
          scoringVersion: '1.0',
          requiredSkillWeight: 0.8,
          partial: 0.6,
          transferable: 0.3,
        },
      },
    }
    let created = false,
      drafted = false
    await page.route('**/api/v1/**', (route) => {
      const req = route.request(),
        path = req.url().split('/api/v1/')[1],
        post = req.method() === 'POST'
      const ok = (json: unknown) => route.fulfill({ json })
      if (path === 'resumes')
        return ok([
          {
            id: 'cv',
            name: 'Graduate CV',
            latestVersion: 1,
            updatedAt: createdAt,
          },
        ])
      if (path === 'resumes/cv/versions')
        return ok([
          {
            id: 'v',
            number: 1,
            fileName: 'CV.pdf',
            createdAt,
            reviewedAt: null,
          },
        ])
      if (path === 'profile/work-eligibility')
        return ok({
          rightsToWork: null,
          sponsorship: null,
          limitedHours: null,
          updatedAt: null,
        })
      if (path.endsWith('/matches/preview'))
        return ok({ authorization, job, version: 1, passages: [chunk] })
      if (path.endsWith('/matches')) {
        if (!post) return ok([])
        expect(req.postDataJSON()).toEqual(report.authorization)
        created = true
        return ok('r')
      }
      if (path === 'matches/r') return ok(report)
      if (path === 'matches/r/cover-letters') {
        const draft = {
          id: 'd',
          citations: [1],
          content: 'Fixture draft',
          updatedAt: createdAt,
        }
        if (!post) return ok(drafted ? [draft] : [])
        expect(req.postDataJSON()).toEqual({
          ...report.authorization,
          letterFor: 'r',
        })
        drafted = true
        return ok(draft)
      }
      return route.fallback()
    })
    await start.click()
    const press = (name: string) =>
      page.getByRole('button', { name, exact: true }).click()
    await press('Preview analysis')
    await expect(page.getByText('Review before sharing')).toBeVisible()
    expect(created).toBe(false)
    await press('Continue with Zhipu')
    await expect(page.getByText('Overall Match Score')).toBeVisible()
    await page.getByText('#1 C#', { exact: false }).click()
    await expect(
      page.locator('details[open]').getByText(/Cosine 0.700/),
    ).toBeVisible()
    await press('Skill gaps')
    await expect(page.getByText('Practise Docker.')).toBeVisible()
    await page.keyboard.press('Home')
    await expect
      .poll(() => page.locator('html').evaluate((el) => el.scrollTop))
      .toBe(0)
    expect(
      await page.locator('html').evaluate((el) => el.scrollWidth),
    ).toBeLessThanOrEqual(width)
    await expect(page.getByText('Job added', { exact: true })).toHaveCount(0)
    if (process.env.SNAP)
      await page.screenshot({
        path: process.env.SNAP + '/match' + width + '.png',
        fullPage: true,
      })
    await press('Recommendations')
    await expect(page.getByText('How did you use SQL?')).toBeVisible()
    await press('Generate Cover Letter')
    expect(drafted).toBe(false)
    await press('Send to Zhipu')
    await page.getByText(/Draft ·/).click()
    await expect(
      page.getByRole('textbox', { name: 'Cover letter', exact: true }),
    ).toHaveValue('Fixture draft')
  })
}
for (const width of [375, 768, 1440]) {
  test(
    'agent history, two turns and authorization ' + width,
    async ({ page }) => {
      await page.setViewportSize({ width, height: 900 })
      await page.emulateMedia({
        colorScheme: width === 375 ? 'dark' : 'light',
        reducedMotion: 'reduce',
      })
      await signIn(page)
      const stamp = '2026-12-01T05:20:00Z'
      const job = {
        id: 'a',
        title: 'Graduate Developer',
        company: 'Synthetic NZ',
        location: 'Auckland',
        salaryMin: null,
        salaryMax: null,
        sourceType: 'Manual',
        createdAt: stamp,
        description: 'Must know SQL',
      }
      const auth = { model: 'glm-4-flash', provider: 'Zhipu', available: true }
      const target = { jobId: 'a', reportId: null, versionId: null }
      let revision = 0,
        external = 0,
        deleted = false
      const turns: unknown[] = []
      const thread = () => ({
        id: 't',
        title: 'List my recently saved jobs.',
        ...auth,
        revision,
        updatedAt: stamp,
      })
      await page.route('**/api/v1/**', (route) => {
        const req = route.request(),
          path = req.url().split('/api/v1/')[1],
          ok = (json: unknown) => route.fulfill({ json })
        if (path === 'resumes') return ok([])
        if (path === 'resume-versions/parsing') return ok(auth)
        if (path === 'agent/threads') return ok(deleted ? [] : [thread()])
        if (path === 'agent/threads/t' && req.method() === 'DELETE') {
          deleted = true
          return ok(true)
        }
        if (path === 'agent/threads/t') return ok({ thread: thread(), turns })
        if (path === 'agent/turns') {
          const body = req.postDataJSON()
          expect(body).toMatchObject({
            provider: 'Zhipu',
            model: 'glm-4-flash',
            consent: true,
            threadId: revision ? 't' : null,
            revision,
          })
          expect(req.postData()).not.toContain('Must know SQL')
          revision++
          turns.push({
            ordinal: revision,
            createdAt: stamp,
            content: body.message,
            reply: '',
            actions: [
              {
                tool: revision === 1 ? 'GetSavedJobs' : 'AnalyzeJob',
                state: revision === 1 ? 'Ready' : 'Review',
                targets: [target],
              },
            ],
          })
          return ok({ thread: thread(), turns })
        }
        if (path === 'jobs/a') return ok(job)
        if (path === 'jobs/a/analysis/preview')
          return ok({
            job,
            authorization: {
              provider: 'Zhipu',
              model: 'embedding-3',
              generationModel: 'glm-4-flash',
              dimensions: 1024,
              consentGiven: false,
              jobHash: 'h',
              profileHash: 'job-only',
              sourceHash: 'job-only',
              versionId: 'empty',
              indexId: 'empty',
            },
          })
        if (path === 'jobs/a/analysis') {
          if (req.method() === 'GET') return route.fulfill({ status: 404 })
          expect(req.postDataJSON()).toMatchObject({
            consentGiven: true,
            jobHash: 'h',
          })
          external++
          return ok({
            ...job,
            jobType: 'Unknown',
            requirements: [
              {
                id: 1,
                term: 'SQL',
                quote: job.description,
                offset: 10,
                kind: 'Technical Skills',
                required: true,
              },
            ],
          })
        }
        return route.fallback()
      })
      await page.getByRole('link', { name: 'Agent', exact: true }).click()
      const press = (name: string) =>
        page.getByRole('button', { name, exact: true }).click()
      await press('Review saved jobs')
      expect(revision).toBe(0)
      if (process.env.SNAP)
        await page.screenshot({
          path: process.env.SNAP + '/agent' + width + '.png',
          fullPage: true,
        })
      await press('Send to Zhipu')
      await expect(
        page.getByText('Graduate Developer', { exact: false }).first(),
      ).toBeVisible()
      await page
        .getByLabel('Message Career Agent')
        .fill('Analyze the first one')
      await press('Send to Zhipu')
      await press('Review job description')
      await expect(
        page.getByRole('dialog').getByText('Job description'),
      ).toBeVisible()
      expect(external).toBe(0)
      await page
        .getByRole('dialog')
        .getByRole('button', { name: 'Send to Zhipu' })
        .click()
      await expect(page.getByText('SQL · Required')).toBeVisible()
      expect(external).toBe(1)
      expect(
        await page.locator('html').evaluate((el) => el.scrollWidth),
      ).toBeLessThanOrEqual(width)
      await press('New chat')
      await press('History')
      await page.getByRole('dialog').getByRole('link').first().click()
      await expect(page.getByText('Analyze the first one')).toBeVisible()
      await press('Delete chat')
      await press('Delete permanently')
      await expect(
        page.getByText('What would you like to work on?'),
      ).toBeVisible()
      expect(deleted).toBe(true)
    },
  )
}

for (const width of [375, 768, 1440]) {
  test('discover practice and planner ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 900 })
    await fixture(page)
    await signIn(page)
    const stamp = '2026-12-01T02:00:00Z'
    let saved = false,
      sent = 0,
      done = false,
      started = false
    const job = {
      title: 'Graduate Software Engineer',
      company: 'Example Ltd',
      description: 'Develop accessible applications with React.',
      location: 'Auckland, New Zealand',
      url: 'https://jobs.ashbyhq.com/example/test',
      published: stamp,
      mode: 'Hybrid',
      type: 'FullTime',
      key: 'vacancy',
      visa: 'Unknown',
      salary: null,
    }
    const session = {
      id: 's',
      jobId: 'j',
      started: stamp,
      revision: 0,
      rounds: [
        {
          topic: 'Motivation',
          question: 'Why this role?',
          answer: null,
          strength: null,
          improve: null,
          followUp: null,
          model: null,
        },
      ],
    }
    await page.route('**/api/v1/**', (route) => {
      const req = route.request(),
        path = req.url().split('/api/v1/')[1],
        ok = (json: unknown) => route.fulfill({ json })
      if (path === 'career/preferences') {
        expect(req.postDataJSON()).toMatchObject({
          city: 'Auckland',
          skills: 'React',
          sponsorship: true,
        })
        return ok(req.postDataJSON())
      }
      if (path === 'career/discover')
        return ok({
          preferences: {
            role: '',
            city: '',
            skills: 'React',
            mode: '',
            type: '',
            minimum: null,
            maximum: null,
            days: 0,
            sponsorship: false,
            confirmedOnly: false,
          },
          results: [
            {
              job,
              signals: ['React'],
              savedId: saved ? 'j' : null,
              similarity: null,
            },
          ],
          updated: stamp,
          failed: [],
          available: true,
          provider: 'Zhipu',
          model: 'embedding-3',
        })
      if (path === 'career/semantic') {
        expect(req.postDataJSON()).toMatchObject({
          keys: ['vacancy'],
          approval: { consent: true, provider: 'Zhipu', model: 'embedding-3' },
        })
        return ok([
          { job, signals: ['React'], savedId: null, similarity: 0.72 },
        ])
      }
      if (path === 'career/discover/vacancy') {
        saved = true
        return ok('j')
      }
      if (path === 'jobs')
        return ok(
          saved
            ? [
                {
                  ...job,
                  id: 'j',
                  salaryMin: null,
                  salaryMax: null,
                  sourceType: 'Ashby',
                  createdAt: stamp,
                },
              ]
            : [],
        )
      if (path === 'jobs/j/matches') return ok([])
      if (path === 'resume-versions/parsing')
        return ok({ available: true, provider: 'Zhipu', model: 'glm-4-flash' })
      if (path === 'career/practice/j') {
        if (req.method() === 'POST') {
          started = true
          return ok(session)
        }
        return ok(started ? [session] : [])
      }
      if (path === 'career/practice/s/answer') {
        expect(req.postDataJSON().approval.consent).toBe(true)
        sent++
        return ok({
          ...session,
          revision: 1,
          rounds: [
            {
              ...session.rounds[0],
              answer: 'Sample answer',
              strength: 'Clear reasoning',
              improve: 'Include an example',
              model: 'Zhipu',
            },
          ],
        })
      }
      if (path.startsWith('career/plans')) {
        if (req.method() === 'PATCH') done = req.postDataJSON().done
        const p = {
          jobId: 'j',
          stage: 'Interview',
          updated: stamp,
          revision: done ? 1 : 0,
          steps: [
            {
              name: 'Practise interview questions',
              delay: 0,
              due: stamp,
              done,
            },
          ],
        }
        return ok(req.method() === 'PATCH' ? p : [p])
      }
      return route.fallback()
    })
    const link = (name: string) =>
      page.getByRole('link', { name, exact: true }).click()
    const click = (name: string) =>
      page.getByRole('button', { name, exact: true }).click()
    const shot = async (name: string) => {
      expect(
        await page.locator('html').evaluate((e) => e.scrollWidth),
      ).toBeLessThanOrEqual(width)
      if (process.env.SNAP)
        await page.screenshot({
          path: process.env.SNAP + '/' + name + width + '.png',
          fullPage: true,
        })
    }
    if (width === 375)
      await page.emulateMedia({ colorScheme: 'dark', reducedMotion: 'reduce' })
    await link('Discover')
    await expect(page.getByText(job.title)).toBeVisible()
    await shot('discover')
    await click('Preferences')
    await page.getByLabel('Location', { exact: true }).fill('Auckland')
    await page.getByLabel('I need visa sponsorship').check()
    await click('Save preferences')
    await expect(page.getByRole('dialog')).toHaveCount(0)
    await click('Semantic sort')
    await expect(page.getByRole('dialog')).toBeVisible()
    await click('Send to Zhipu')
    await expect(page.getByText('Semantic similarity · 0.72')).toBeVisible()
    await click('Show all')
    await page.getByLabel('Search vacancies').fill('marketing')
    await expect(page.getByText(/No results/)).toBeVisible()
    await page.getByLabel('Search vacancies').clear()
    await click('Save job')
    await expect(page.getByText('Analyze Match')).toBeVisible()
    await link('Practice')
    await click('Start practice')
    await page.getByLabel('Your answer').fill('Sample answer')
    await shot('practice')
    await click('Review with AI')
    expect(sent).toBe(0)
    await click('Send to Zhipu')
    await expect(page.getByText('Clear reasoning')).toBeVisible()
    expect(sent).toBe(1)
    await link('Planner')
    await expect(page.getByText('Practise interview questions')).toBeVisible()
    await shot('planner')
    const calendar = page.waitForEvent('download')
    await click('Download calendar')
    expect((await calendar).suggestedFilename()).toBe('CareerPilot.ics')
    await page.getByRole('checkbox').check()
    await expect(page.getByText('1 of 1 complete')).toBeVisible()
  })
}
for (const width of [375, 768, 1440]) {
  test('agent studio memory and scheduled tasks ' + width, async ({ page }) => {
    await page.setViewportSize({ width, height: 920 })
    await page.emulateMedia({
      colorScheme: width === 375 ? 'dark' : 'light',
      reducedMotion: 'reduce',
    })
    await fixture(page)
    await signIn(page)
    const stamp = '2026-12-01T02:00:00Z'
    const m = {
      provider: 'Zhipu',
      model: 'embedding-3',
      generationModel: 'glm-4-flash',
      dimensions: 1024,
      available: true,
    }
    const note = {
      ...m,
      id: 'm',
      created: stamp,
      text: 'Hybrid roles in Auckland',
      similarity: null,
    }
    let saved = false,
      launched = false,
      state = 'Waiting',
      removed = false
    const step = { tool: 'AnalyzeJob', position: 1, query: '' }
    const task = () => ({
      id: 't',
      revision: 3,
      updated: stamp,
      state,
      data: {
        request: {
          goal: 'Analyze this role',
          cycles: 3,
          provider: m.provider,
          model: m.generationModel,
          jobId: null,
          versionId: null,
          memoryIds: ['m'],
        },
        past: null,
        nextAt: null,
        error: null,
        plan: [step],
        log: [
          {
            agent: 'Evidence analyst',
            step,
            action: { tool: 'AnalyzeJob', state: 'SelectJob', targets: [] },
            acknowledged: false,
            guidance: null,
          },
        ],
        reviews: [],
      },
    })
    await page.route('**/api/v1/**', (route) => {
      const req = route.request(),
        path = req.url().split('/api/v1/')[1],
        ok = (json: unknown) => route.fulfill({ json })
      if (path === 'resume-versions/parsing')
        return ok({ ...m, model: m.generationModel })
      if (path === 'resumes') return ok([])
      if (path === 'agent/studio') return ok(m)
      if (path === 'agent/memory/extract') return ok([note.text])
      if (path === 'agent/memory') {
        if (req.method() === 'POST') {
          expect(req.postDataJSON()).toMatchObject({
            consent: true,
            text: note.text,
            model: 'embedding-3',
          })
          saved = true
          return ok(note)
        }
        return ok(saved ? [note] : [])
      }
      if (path === 'agent/memory/search')
        return ok([{ ...note, similarity: 0.87 }])
      if (path === 'agent/memory/m') {
        saved = false
        return ok(true)
      }
      if (path === 'agent/runs') {
        if (req.method() === 'POST') {
          expect(req.postDataJSON()).toMatchObject({
            cycles: 3,
            goal: 'Analyze this role',
            memoryIds: ['m'],
            consent: true,
          })
          launched = true
          return ok(task())
        }
        return ok(launched && !removed ? [task()] : [])
      }
      if (path === 'agent/runs/t/cancel') {
        state = 'Cancelled'
        return ok(task())
      }
      if (path === 'agent/runs/t' && req.method() === 'DELETE') {
        removed = true
        return ok(true)
      }
      return route.fallback()
    })
    const click = (name: string) =>
      page.getByRole('button', { name, exact: true }).click()
    const shot = async (name: string) => {
      expect(
        await page.locator('html').evaluate((e) => e.scrollWidth),
      ).toBeLessThanOrEqual(width)
      if (process.env.SNAP)
        await page.screenshot({
          path: process.env.SNAP + '/' + name + width + '.png',
          fullPage: true,
        })
    }
    await page.getByRole('link', { name: 'Agent', exact: true }).click()
    await click('Memory')
    await page
      .getByLabel('Preference or question')
      .fill('Hybrid roles in Auckland are my goal.')
    await click('Extract preferences')
    await page.getByRole('button', { name: /Hybrid roles/ }).click()
    expect(saved).toBe(false)
    await click('Save note')
    await click('Attach note')
    await page.getByLabel('Preference or question').fill('What location?')
    await click('Semantic search')
    await expect(page.getByText(/Similarity 0.870/)).toBeVisible()
    await page.mouse.wheel(0, -2000)
    await shot('memory')
    await click('Use in task')
    await page.getByLabel('Task goal').fill('Analyze this role')
    await page
      .getByRole('combobox', { name: 'Schedule', exact: true })
      .selectOption('3')
    expect(launched).toBe(false)
    await click('Start with Zhipu')
    await expect(page.getByText('Waiting', { exact: true })).toBeVisible()
    await page.mouse.wheel(0, -2000)
    await shot('tasks')
    await click('Cancel task')
    await expect(page.getByText('Cancelled', { exact: true })).toBeVisible()
    if (
      !(await page
        .getByRole('button', { name: 'Delete task', exact: true })
        .isVisible())
    )
      await page.getByText('Cancelled', { exact: true }).click()
    await click('Delete task')
    await click('Delete task permanently')
    await expect(page.getByText(/Your plans, results/)).toBeVisible()
    await click('Memory')
    await click('Forget')
    await click('Delete note')
    await expect(
      page.getByText('No notes available for this view.'),
    ).toBeVisible()
  })
}

for (const width of [375, 768, 1440]) {
  test(
    'hiring portals approval and private applications ' + width,
    async ({ page }) => {
      await page.setViewportSize({ width, height: 940 })
      await page.emulateMedia({
        colorScheme: width === 375 ? 'dark' : 'light',
        reducedMotion: 'reduce',
      })
      await fixture(page)
      let account = 'owner',
        registered = false,
        approved = false,
        posted = false,
        published = false,
        sent = false,
        withdrawn = false,
        invited = false
      const stamp = '2026-12-01T05:20:00Z'
      const key = '16377c61-d038-4024-8be2-61b8c0532e77'
      const company = () => ({
        id: 'c',
        name: 'Example NZ',
        contact: 'hr@example.test',
        website: 'https://example.test/',
        status: approved ? 'Approved' : 'Pending',
        reason: '',
        revision: 1,
      })
      const role = () => ({
        id: key,
        companyId: 'c',
        company: 'Example NZ',
        title: 'Graduate Developer',
        location: 'Auckland',
        mode: 'Hybrid',
        type: 'FullTime',
        description: 'Build accessible software with React.',
        updated: stamp,
        status: published ? 'Published' : 'Pending',
        reason: '',
        revision: 1,
      })
      const receipt = () => ({
        id: 's',
        openingId: key,
        company: 'Example NZ',
        title: 'Graduate Developer',
        updated: stamp,
        status: withdrawn ? 'Withdrawn' : invited ? 'Interview' : 'Applied',
        revision: 0,
      })
      await page.route('**/api/v1/**', (route) => {
        const req = route.request(),
          path = req.url().split('/api/v1/')[1],
          ok = (json: unknown) => route.fulfill({ json })
        if (path === 'auth/me')
          return ok({
            id: account,
            email: account + '@example.test',
            displayName: 'Sample',
            isAdmin: account === 'admin',
            workspace:
              account === 'admin'
                ? 'Admin'
                : account === 'owner' && registered
                  ? 'Employer'
                  : 'Seeker',
            employerRegistration: account === 'owner' && !registered,
          })
        if (path === 'portal/employer') {
          if (req.method() === 'POST') {
            registered = true
            return ok(company())
          }
          return ok({
            company: registered ? company() : null,
            openings: posted ? [role()] : [],
            candidates:
              sent && !withdrawn
                ? [
                    {
                      ...receipt(),
                      name: 'Sample',
                      email: 'sample@example.test',
                      resume: '',
                      message: 'Please review my application.',
                    },
                  ]
                : [],
          })
        }
        if (path === 'portal/admin') {
          expect(account).toBe('admin')
          return ok({
            companies: [company()],
            openings: posted ? [role()] : [],
            events: [],
          })
        }
        if (path === 'portal/admin/company/c') {
          approved = true
          return ok(true)
        }
        if (path === 'portal/employer/jobs') {
          posted = true
          return ok(key)
        }
        if (path === 'portal/admin/opening/' + key) {
          published = true
          return ok(true)
        }
        if (path === 'career/discover')
          return ok({
            preferences: {
              role: '',
              city: '',
              skills: '',
              mode: '',
              type: '',
              minimum: null,
              maximum: null,
              days: 0,
              sponsorship: false,
              confirmedOnly: false,
            },
            results: [
              {
                job: {
                  ...role(),
                  key,
                  url: '/opportunities/' + key,
                  published: stamp,
                  visa: 'Unknown',
                  salary: null,
                },
                savedId: null,
                signals: [],
                similarity: null,
              },
            ],
            updated: stamp,
            failed: [],
            provider: 'Zhipu',
            model: 'embedding-3',
            available: false,
          })
        if (path === 'portal/jobs/' + key) return ok(role())
        if (path === 'portal/jobs/' + key + '/apply') {
          expect(req.postDataJSON()).toMatchObject({
            consent: true,
            resume: '',
            message: 'Please review my application.',
          })
          sent = true
          return ok('s')
        }
        if (path === 'portal/applications') return ok(sent ? [receipt()] : [])
        if (path === 'portal/employer/applications/s') {
          invited = true
          return ok(true)
        }
        if (path === 'portal/applications/s/withdraw?revision=0') {
          withdrawn = true
          return ok(true)
        }
        return route.fallback()
      })
      const click = (name: string) =>
        page.getByRole('button', { name, exact: true }).click()
      const link = (name: string) =>
        page.getByRole('link', { name, exact: true }).click()
      const login = async (who: string, area: string) => {
        account = who
        await page.goto('/login')
        await link(area)
        await page.getByLabel('Email address').fill(who + '@example.test')
        await page
          .getByLabel('Password', { exact: true })
          .fill('example-test-password')
        await click('Sign in')
      }
      const shot = async (name: string) => {
        expect(
          await page.locator('html').evaluate((e) => e.scrollWidth),
        ).toBeLessThanOrEqual(width)
        if (process.env.SNAP)
          await page.screenshot({
            path: process.env.SNAP + '/' + name + width + '.png',
            fullPage: true,
          })
      }
      await login('owner', 'Employer')
      await page.getByLabel('Company name').fill('Example NZ')
      await page.getByLabel('Company website').fill('https://example.test')
      await page.getByLabel('Work email').fill('hr@example.test')
      await click('Submit for review')
      await expect(page.getByText('Pending', { exact: true })).toBeVisible()
      await login('admin', 'Job seeker')
      await expect(page).toHaveURL(/\/admin$/)
      await expect(page.getByText('Example NZ')).toBeVisible()
      await shot('admin')
      await click('Approve company')
      await click('Confirm decision')
      await expect(page.getByText('No records in this view.')).toBeVisible()
      await login('owner', 'Employer')
      await click('New posting')
      await page.getByLabel('Role title').fill('Graduate Developer')
      await page.getByLabel('Location').fill('Auckland')
      await page
        .getByLabel('Job description')
        .fill('Build accessible software with React.')
      await click('Submit posting')
      await expect(page.getByText('Graduate Developer')).toBeVisible()
      await shot('employer')
      await login('admin', 'Admin')
      await link('Postings')
      await click('Publish job')
      await click('Confirm decision')
      await expect(page.getByText('No records in this view.')).toBeVisible()
      await login('candidate', 'Job seeker')
      await link('Discover')
      await link('Review & apply →')
      await page
        .getByLabel('Message to employer')
        .fill('Please review my application.')
      await click('Review application')
      expect(sent).toBe(false)
      await click('Submit to Example NZ')
      await expect(page.getByText('Applied', { exact: true })).toBeVisible()
      await login('owner', 'Employer')
      await link('Applicants')
      await click('Move to interview')
      await click('Confirm status')
      await expect(page.getByText('Interview', { exact: true })).toBeVisible()
      await login('candidate', 'Job seeker')
      await link('Profile')
      await link('My applications')
      await click('Withdraw')
      await click('Confirm withdrawal')
      await expect(page.getByText('Withdrawn', { exact: true })).toBeVisible()
      await login('candidate', 'Admin')
      await expect(page).toHaveURL(/\/dashboard$/)
      await page.goto('/employer/jobs')
      await page.getByLabel('Email address').fill('candidate@example.test')
      await page
        .getByLabel('Password', { exact: true })
        .fill('example-test-password')
      await click('Sign in')
      await expect(page).toHaveURL(/\/dashboard$/)
    },
  )
}
