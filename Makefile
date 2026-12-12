SERVER_PORT    ?= 5099
PUBLISH_FOLDER ?= publish

.PHONY: help dev stage prod watch build clean rebuild publish stop health android

help:            ## Show all commands
	@grep -E '^[a-z-]+:.*##' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  make %-10s %s\n", $$1, $$2}'

dev:             ## Run with DEV backend   (dev-api.saraemart.com)
	@$(MAKE) -s android
	dotnet run --launch-profile dev

stage:           ## Run with STAGE backend (prod.saraemart.com)
	@$(MAKE) -s android
	dotnet run --launch-profile stage

prod:            ## Run with PROD backend  (prod.saralifestyle.com)
	@$(MAKE) -s android
	dotnet run --launch-profile prod

watch:           ## Run DEV with auto-restart on code change
	@$(MAKE) -s android
	dotnet watch run --launch-profile dev

build:           ## Build
	dotnet build

clean:           ## Delete build output
	dotnet clean
	rm -rf bin obj $(PUBLISH_FOLDER)

rebuild: clean build  ## Clean + build

publish:         ## Build release files into ./publish (set ASPNETCORE_ENVIRONMENT on the server)
	dotnet publish -c Release -o $(PUBLISH_FOLDER)

stop:            ## Stop the server (port 5099)
	@lsof -ti tcp:$(SERVER_PORT) | xargs kill 2>/dev/null && echo "stopped" || echo "not running"

health:          ## Check the server is running (environment + backend are in the startup log)
	@curl -s localhost:$(SERVER_PORT)/__proxy/health && echo || echo "not running"

android:         ## Let a USB Android phone reach this server at localhost:$(SERVER_PORT)
	@adb reverse tcp:$(SERVER_PORT) tcp:$(SERVER_PORT) >/dev/null 2>&1 && echo "Android phone: localhost:$(SERVER_PORT) -> this Mac" || echo "No Android phone connected (skipped adb reverse)"
