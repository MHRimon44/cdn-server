SERVER_PORT    ?= 5099
PUBLISH_FOLDER ?= publish

.PHONY: help run watch env build clean rebuild publish stop health android

help:            ## Show all commands
	@grep -E '^[a-z-]+:.*##' $(MAKEFILE_LIST) | awk -F':.*## ' '{printf "  make %-10s %s\n", $$1, $$2}'

run:             ## Run the server. The uncommented block in .env decides dev / stage / prod
	@$(MAKE) -s env
	@$(MAKE) -s android
	dotnet run --launch-profile run

watch:           ## Run with auto-restart on code change
	@$(MAKE) -s android
	dotnet watch run --launch-profile run

env:             ## Show which .env block is active (keys hidden)
	@grep -E '^(ENVIRONMENT|ORIGIN_BASE_URL|SWAGGER_ENABLED)=' .env | sed 's/^/  .env -> /' || echo "  .env missing or no block uncommented"

build:           ## Build
	dotnet build

clean:           ## Delete build output
	dotnet clean
	rm -rf bin obj $(PUBLISH_FOLDER)

rebuild: clean build  ## Clean + build

publish:         ## Build release files into ./publish (includes .env: check the active block first!)
	@echo "Publishing with:"; $(MAKE) -s env
	dotnet publish -c Release -o $(PUBLISH_FOLDER)

stop:            ## Stop the server (port 5099)
	@lsof -ti tcp:$(SERVER_PORT) | xargs kill 2>/dev/null && echo "stopped" || echo "not running"

health:          ## Check the server is running (environment + backend are in the startup log)
	@curl -s localhost:$(SERVER_PORT)/__proxy/health && echo || echo "not running"

android:         ## Let a USB Android phone reach this server at localhost:$(SERVER_PORT)
	@adb reverse tcp:$(SERVER_PORT) tcp:$(SERVER_PORT) >/dev/null 2>&1 && echo "Android phone: localhost:$(SERVER_PORT) -> this Mac" || echo "No Android phone connected (skipped adb reverse)"
